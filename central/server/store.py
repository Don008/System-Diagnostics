import os,json,hashlib,secrets
from pathlib import Path
from datetime import datetime,timezone,timedelta
import psycopg
from psycopg.rows import dict_row
from domain import companies,classify

root=Path(os.getenv('DIAGNOSTICS_DIR','/run/diagnostics'))
def settings():return json.loads((root/'settings.json').read_text())
def db(database=None):
    return psycopg.connect(host=os.getenv('PGHOST','127.0.0.1'),port=int(os.getenv('PGPORT',5432)),dbname=database or os.getenv('PGDATABASE','postgres'),user=os.getenv('PGUSER','postgres'),password=(root/'password').read_text().strip(),row_factory=dict_row,connect_timeout=5,options='-c timezone=UTC -c statement_timeout=20000')
def digest(secret):return hashlib.sha256(secret.encode()).hexdigest()
def audit(conn,user,event,target=''):
    conn.execute('insert into audit(actor,event,target) values(%s,%s,%s)',(user,event,str(target)))
def init():
    with db() as c:c.execute(Path(__file__).with_name('schema.sql').read_text())
def invite(c,name,uid,ticket):
    c.execute("insert into devices(id,name,ticket,expires) values(%s,%s,%s,now()+interval '1 day')",(uid,name,digest(ticket)))
def fleet(c,uid=None):
    config=settings()
    query="""select d.id,d.name,d.version,d.seen,d.company,d.location,d.asset,d.revoked,d.registered,x.at,x.summary
    from devices d left join lateral (select at,summary from scans where device=d.id order by at desc limit 1)x on true"""
    records=c.execute(query+(' where d.id=%s' if uid else ''),(uid,) if uid else ()).fetchall()
    for d in records:
        d.update(d.pop('summary') or dict(health='Pending',categories=[],components=[],alarms=[]))
        d['id']=str(d['id'])
        d['company']=d['company'] or companies.get((d.get('domain') or '').upper())
        d['location']=d['location'] or classify(d.get('ips',[]),config.get('subnets',{}))
        d['offline']=datetime.now(timezone.utc)-(d['seen'] or d['registered'])>timedelta(hours=config['offlineHours'])
        d['deployment']='Revoked' if d['revoked'] else 'Pending' if not d['seen'] else 'Offline' if d['offline'] else 'Online'
        if d['asset'] and config.get('glpiWeb','').startswith('https://'):d['link']=config['glpiWeb'].rstrip('/')+'/front/computer.form.php?id='+str(int(d['asset']))
    return records
