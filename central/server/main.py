import json,secrets,hashlib,uuid,os
from datetime import datetime,timezone,timedelta
from contextlib import asynccontextmanager
from pathlib import Path
from fastapi import FastAPI,Depends,HTTPException,Request,Header,Body
from fastapi.security import HTTPBasic,HTTPBasicCredentials
from fastapi.staticfiles import StaticFiles
from fastapi.responses import Response
from psycopg.types.json import Jsonb
from store import db,root,audit,digest,init,invite,fleet
from domain import compare,companies,sites,parts,summarize

@asynccontextmanager
async def lifespan(app):
    init()
    yield
app=FastAPI(lifespan=lifespan,docs_url=None,redoc_url=None,openapi_url=None)
basic=HTTPBasic()
@app.middleware("http")
async def guard(request:Request,call_next):
    if request.method=='POST':
        length=request.headers.get('content-length','')
        if not length.isdigit() or int(length)>12*1024**2:return Response(status_code=413)
        if not request.headers.get('content-type','').startswith('application/json'):return Response(status_code=415)
        if not request.url.path.startswith('/api/agent/') and request.headers.get('x-diagnostics')!='1':return Response(status_code=403)
    response=await call_next(request)
    response.headers.update({'Cache-Control':'no-store','X-Content-Type-Options':'nosniff','Referrer-Policy':'no-referrer','Content-Security-Policy':"default-src 'self'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'"})
    return response
def user(auth:HTTPBasicCredentials=Depends(basic)):
    users=json.loads((root/'users.json').read_text())
    role,salt,verifier=users.get(auth.username,('', '00'*16,''))
    value=hashlib.scrypt(auth.password.encode(),salt=bytes.fromhex(salt),n=16384,r=8,p=1).hex()
    if role not in ('reader','technician','admin') or not secrets.compare_digest(verifier,value):
        raise HTTPException(401,headers={'WWW-Authenticate':'Basic'})
    return auth.username,role
def require(u,admin=True):
    if u[1] not in (['admin'] if admin else ['admin','technician']):raise HTTPException(403)
def check(ok):
    if not ok:raise HTTPException(422,'Invalid request')
@app.post('/internal/computer')
def computer_grant(request:Request,b:dict, x_diagnostics_gateway:str=Header(default='')):
    import re
    path=os.getenv('DIAGNOSTICS_GATEWAY_KEY_FILE')
    if not path or not request.client or request.client.host!='127.0.0.1':raise HTTPException(403)
    expected=Path(path).read_text().strip()
    if len(expected)<43 or not secrets.compare_digest(expected.encode(),x_diagnostics_gateway.encode()):raise HTTPException(403)
    sid=b.get('sid','');name=b.get('name','')
    check(isinstance(sid,str) and re.fullmatch(r'S-1-5-21-(?:[0-9]{1,10}-){3}[0-9]{1,10}',sid))
    check(isinstance(name,str) and re.fullmatch('[A-Z0-9][A-Z0-9-]{0,14}',name))
    with db() as c:
        c.execute('lock table computer_bindings in share row exclusive mode')
        old=c.execute('select d.* from devices d join computer_bindings a on d.id=a.device where a.sid=%s for update',(sid,)).fetchone()
        ticket=secrets.token_urlsafe(40)
        if old:
            if old['credential'] or old['revoked'] or old['name'].upper()!=name:raise HTTPException(409)
            uid=old['id']
            c.execute("update devices set ticket=%s,expires=now()+interval '24 hours' where id=%s",(digest(ticket),uid))
        else:
            if c.execute("select 1 from devices where upper(split_part(name,'.',1))=%s",(name,)).fetchone():raise HTTPException(409)
            uid=uuid.uuid4()
            invite(c,name,uid,ticket)
            c.execute('insert into computer_bindings(sid,device) values(%s,%s)',(sid,uid))
        audit(c,sid,'Kerberos enrollment',uid)
        return dict(id=uid,ticket=ticket)

@app.post('/api/agent/{uid}/{op}')
def agent(uid:uuid.UUID,op:str,b:dict=Body(),authorization:str=Header()):
    if not authorization.startswith('Bearer '):raise HTTPException(401)
    key=digest(authorization[7:])
    with db() as c:
        d=c.execute('select * from devices where id=%s for update',(uid,)).fetchone()
        if not d or d['revoked']:raise HTTPException(401)
        if op=='enroll':
            check(isinstance(b.get('key'),str) and 48<=len(b['key'])<=128)
            new=digest(b['key'])
            if not d['ticket'] or not secrets.compare_digest(key,d['ticket']) or d['expires']<datetime.now(timezone.utc) or d['credential'] not in (None,new):raise HTTPException(401)
            c.execute('update devices set credential=%s,name=%s,version=%s,seen=now() where id=%s',(new,str(b['name'])[:128],str(b['version'])[:32],uid))
        else:
            if not secrets.compare_digest(key,d['credential'] or ''):raise HTTPException(401)
            c.execute('update devices set seen=now(),ticket=null where id=%s',(uid,))
            if op=='rotate':
                check(isinstance(b.get('key'),str) and 48<=len(b['key'])<=128)
                c.execute('update devices set credential=%s where id=%s',(digest(b['key']),uid))
            elif op=='heartbeat':
                c.execute('update devices set version=%s where id=%s',(str(b['version'])[:32],uid))
                return {'ok':True}
            elif op=='reports':
                try:
                    s=b['scan'];sid=uuid.UUID(s['Id']);at=datetime.fromisoformat(b['at'])
                    check(s['Type'] in ('Quick','Full') and s['Rows'] and at.tzinfo and at<datetime.now(timezone.utc)+timedelta(minutes=10))
                    check(isinstance(s['Computer'],str) and 0<len(s['Computer'])<=128 and len(s['Rows'])<30000)
                    summary=summarize(b)
                    from ipaddress import ip_address
                    for ip in summary['ips']:ip_address(ip)
                    check(all(isinstance(summary[k],(int,float,type(None))) for k in ('cpuPct','ramPct','gpuC','cpuC')))
                except (KeyError,TypeError,ValueError,AttributeError,IndexError):raise HTTPException(422,'Invalid scan')
                added=c.execute('insert into scans(device,id,at,summary,payload) values(%s,%s,%s,%s,%s) on conflict do nothing',(uid,sid,at,Jsonb(summary),Jsonb(b))).rowcount
                if not added:
                    original=c.execute("select payload from scans where device=%s and id=%s",(uid,sid)).fetchone()
                    if original['payload']!=b:raise HTTPException(409,'Scan ID already used with different data')
                    return {'duplicate':True}
                c.execute('update devices set name=%s where id=%s and not exists(select 1 from scans where device=%s and at>%s)',(s['Computer'],uid,uid,at))
            else:raise HTTPException(404)
        audit(c,str(uid),op)
    return {'ok':True}
@app.get('/api/fleet')
def all_devices(u=Depends(user)):
    with db() as c:return dict(role=u[1],companies=sorted(set(companies.values())),sites=sites,machines=fleet(c))
@app.get('/api/trends')
def trends(u=Depends(user)):
    with db() as c:
        return c.execute("""select device, date_trunc('month',at) as month,avg((summary->>'cpuPct')::float) cpu,
        avg((summary->>'gpuC')::float) gpu,avg((summary->>'coverage')::float) coverage,
        bool_or(summary->'alarms' ? 'Disk failure prediction') failure
        from scans where at>now()-interval '12 months' group by 1,2 order by 2""").fetchall()
@app.get('/api/machine/{uid}')
def machine(uid:uuid.UUID,scan:uuid.UUID|None=None,u=Depends(user)):
    with db() as c:
        history=c.execute("select id,at,summary,payload->'scan'->>'Type' as mode from scans where device=%s order by at desc limit 100",(uid,)).fetchall()
        record=c.execute("select payload from scans where device=%s and id=%s",(uid,scan or history[0]['id'])).fetchone() if history else None
        if not record:raise HTTPException(404)
        audit(c,u[0],'view',uid)
        report=record['payload']
        current=next((x for x in history if str(x['id'])==report['scan']['Id']),None)
        changes=None
        if current:
            before=next((x for x in history if x['at']<current['at'] and x['mode']==current['mode']),None)
            if before:
                previous=c.execute("select payload from scans where device=%s and id=%s",(uid,before['id'])).fetchone()['payload']
                changes=compare(before,current,previous,report)
        return dict(history=history,report=report,changes=changes)
@app.get('/api/issues')
def issues(u=Depends(user)):
    with db() as c:
        return c.execute("""select d.id,f from devices d cross join lateral
        (select payload from scans where device=d.id order by at desc limit 1)x
        cross join lateral jsonb_array_elements(x.payload->'decisions')f where (f->>'priority')::int<5""").fetchall()
@app.post('/api/invite')
def create(b:dict,u=Depends(user)):
    require(u)
    uid=uuid.uuid4();ticket=secrets.token_urlsafe(40)
    with db() as c:
        invite(c,str(b.get('name','Pending'))[:128],uid,ticket)
        audit(c,u[0],'invite',uid)
    return dict(id=uid,ticket=ticket)
@app.post('/api/manage/{uid}/{action}')
def manage(uid:uuid.UUID,action:str,b:dict,u=Depends(user)):
    require(u,action!='classify')
    with db() as c:
        if not c.execute('select id from devices where id=%s for update',(uid,)).fetchone():raise HTTPException(404)
        if action=='revoke':c.execute('update devices set revoked=true,ticket=null,credential=null where id=%s',(uid,))
        elif action=='classify':
            check(b.get('company') in [None,*companies.values()] and b.get('location') in [None,*sites])
            c.execute('update devices set company=%s,location=%s where id=%s',(b.get('company'),b.get('location'),uid))
        elif action=='purchase':
            check(b['component'] in parts and b['priority'] in range(1,6) and type(b['confirmed'])==bool and 2000<=b['fy']<=2200 and b['reason'].strip())
            c.execute('insert into purchases values(%s,%s,%s,%s,%s,%s) on conflict(device,component,fy) do update set priority=excluded.priority,confirmed=excluded.confirmed,reason=excluded.reason',(uid,b['component'],b['fy'],b['priority'],b['confirmed'],b['reason'][:512]))
        else:raise HTTPException(404)
        audit(c,u[0],action,uid)
    return {'ok':True}
@app.get('/api/budget')
def budget(u=Depends(user)):
    with db() as c:return dict(prices=c.execute('select * from prices').fetchall(),items=c.execute('select * from purchases left join prices using(component)').fetchall())
@app.post('/api/price')
def price(b:dict,u=Depends(user)):
    require(u);check(b['component'] in parts and type(b['inr']) in (float,int) and 0<=b['inr']<1e12)
    with db() as c:
        c.execute('insert into prices values(%s,%s) on conflict(component) do update set inr=excluded.inr',(b['component'],b['inr']))
        audit(c,u[0],'price',b['component'])
    return {'ok':True}
@app.get('/api/audit')
def logs(u=Depends(user)):
    require(u)
    with db() as c:return c.execute('select * from audit order by at desc limit 500').fetchall()
@app.post('/api/export/{fmt}')
def export(fmt:str,b:dict,u=Depends(user)):
    from exports import generate
    ids=set(b.get('ids',[]));check(0<len(ids)<=5000 and fmt in ('csv','pdf','xlsx','html','zip','individual'))
    with db() as c:
        rows=[d for d in fleet(c) if d['id'] in ids]
        check(len(rows)==len(ids))
        audit(c,u[0],'export '+fmt,len(rows))
        data=generate(fmt,rows,c)
    return Response(data,media_type='application/octet-stream')
if os.getenv('DIAGNOSTICS_LOCAL_WEB'):
    app.mount('/',StaticFiles(directory=Path(__file__).parent.parent/'web',html=True),name='local')
