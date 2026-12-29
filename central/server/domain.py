import ipaddress, re
from datetime import datetime, timezone
from statistics import mean

import os,json
from pathlib import Path
policy_file=Path(os.getenv("DIAGNOSTICS_DIR","/run/diagnostics"))/"settings.json"
policy=json.loads(policy_file.read_text()) if policy_file.is_file() else {}
companies={k.upper():v for k,v in policy.get("companies",{}).items()}
sites=policy.get("sites",[])
parts=['RAM','SSD','Failed disk','GPU','Complete machine']
def classify(ips,mapping):
    nets=sorted(((ipaddress.ip_network(net),site) for net,site in mapping.items()),key=lambda x:-x[0].prefixlen)
    matches=set()
    for ip in ips:
        for net,site in nets:
            if ipaddress.ip_address(ip) in net:
                matches.add(site)
                break
    return next(iter(matches)) if len(matches)==1 else None

def compare(before,current,previous,report):
    def signals(doc):
        return {(f['Component'],f['Issue'],f['Source'],f['Severity']) for f in doc['decisions'] if f['priority']<5}
    old,new=signals(previous),signals(report)
    keys=('coverage','warnings','critical','freeGB','ramPct','cpuPct','gpuC','cpuC')
    deltas={}
    for k in keys:
        a,b=before['summary'].get(k),current['summary'].get(k)
        if all(type(v) in (float,int) for v in (a,b)):deltas[k]=round(b-a,2)
    return dict(before=before,delta=deltas,added=sorted(new-old),absent=sorted(old-new))

def categories(f):
    c,i,v,src=[f[k] for k in ('Component','Issue','Value','Source')]
    alert=f['Severity'] in ('WARNING','CRITICAL')
    if f['replacement'].startswith('Replacement'):yield 'Hardware replacement'
    if f['upgrade'].startswith('Conditional'):yield 'Hardware upgrades'
    if f['Severity'] in ('UNKNOWN','NOT SUPPORTED','NOT TESTED'):yield 'Incomplete diagnostics'
    if f['priority']==3:yield 'Preventive maintenance'
    if not alert:return
    if src=='Capacity rule' or i.endswith('free %'):yield 'Low storage'
    if c=='Storage' and src in ('SMART','smartctl','Storage prediction','StorageReliabilityCounter') or i.startswith('RAID •'):yield 'Disk failure risk'
    if c in ('RAM','CPU') and (src=='Workload' or i=='Sustained utilization'):yield c+' bottlenecks'
    if c=='GPU' or 'nvlddmkm' in i:yield 'GPU problems'
    if re.search('thermal|temperature',i,re.I) or src=='NVIDIA-SMI XML':yield 'Overheating'
    if src=='Integrity review':yield 'Windows corruption'
    if i.startswith('Application Error'):yield 'Application crashes'
    if 'PnP' in src or 'Display •' in i:yield 'Driver issues'

def alerts(f):
    if f['Severity'] not in ('WARNING','CRITICAL'):return
    i=f['Issue']
    if f['replacement'].startswith(('Replacement recommended','Replacement required')):yield 'Disk failure prediction'
    if i.startswith('RAID •'):yield 'RAID degradation'
    if 'Overheating' in f['categories'] and f['Severity']=='CRITICAL':yield 'Critical temperature'
    if re.search(r'\bcount (?:[2-9]|\d{2,})\b',f['Value']):
        if 'BugCheck' in i or 'WER-SystemError' in i:yield 'Repeated BSOD'
        if 'WHEA' in i:yield 'Repeated hardware errors'

def summarize(body):
    s=body['scan']
    rows=s['Rows']
    def val(issue):
        return next((r['Value'] for r in rows if r['Issue']==issue),'')
    def field(line,k):
        m=re.search(r'(?:^|\|\s*)'+re.escape(k)+r'=([^|\n]*)',line)
        return m[1].strip() if m else None
    system=val('Win32_ComputerSystem')
    def avg(k):
        vs=[a['Values'].get(k) for a in s['Samples']]
        vs=[x for x in vs if type(x) in (int,float)]
        return round(mean(vs),2) if vs else None
    volumes=[]
    for r in rows:
        if re.fullmatch('[A-Za-z]:',r['Issue']):
            size,free=(field(r['Value'],k) for k in ('Size','FreeSpace'))
            if size and free and size.isdigit() and free.isdigit() and 0<=int(free)<=int(size) and int(size):
                volumes.append((int(size),int(free)))
    size=sum(x for x,y in volumes)
    free=sum(y for x,y in volumes)
    worst=max((100*(x-y)/x for x,y in volumes),default=None)
    ips=[ip for n in body['nics'] for ip in n['ips']]
    findings=body['decisions']
    for f in findings:f['categories']=list(categories(f))
    issues=[f for f in findings if f['priority']<5]
    critical=sum(r['Severity']=='CRITICAL' for r in rows)
    warning=sum(r['Severity']=='WARNING' for r in rows)
    known,total=map(int,body['coverage'].split('/')) if '/' in body['coverage'] else (0,0)
    incomplete=not total or known<total or s.get('OverallScore') is None
    health='Critical' if critical else 'Warning' if warning else 'Incomplete' if incomplete or not body['assessment'].startswith('Healthy') else 'Healthy'
    alarms={a for f in issues for a in alerts(f)}
    if worst is not None and worst>=95:alarms.add('Critical storage capacity')
    ram=field(system,'TotalPhysicalMemory')
    smart=[r for r in rows if r['Source']=='SMART' or r['Issue'].endswith(' smart_status')]
    disk='Review' if any('Disk failure risk' in f['categories'] for f in issues) else 'Partial' if any(f['Component']=='Storage' and 'Incomplete diagnostics' in f['categories'] for f in issues) else 'SMART checks passed' if smart and all(r['Severity']=='PASS' for r in smart) else None
    return dict(domain=field(system,'Domain'),manufacturer=field(system,'Manufacturer'),model=field(system,'Model'),
        serial=field(val('Win32_BIOS'),'SerialNumber'),uuid=body['machine'].get('uuid'),kind=body['machine'].get('kind'),
        ips=ips,mac=[n['mac'] for n in body['nics']],os=val('OS / build / uptime').split(' • ')[0],
        cpu=field(val('Win32_Processor'),'Name'),ramGB=round(int(ram)/2**30,1) if ram and ram.isdigit() else None,
        gpu=[r['Issue'].split(' • ')[-1] for r in rows if r['Issue'].startswith('Display adapter')],
        cpuPct=avg('CPU %'),ramPct=avg('RAM %'),gpuC=avg('GPU °C'),cpuC=avg('CPU °C') if avg('CPU °C') is not None else next((float(v) for v in [val('CPU package / core °C')] if re.fullmatch(r'\d+(\.\d+)?',v)),None),
        capacityGB=round(size/1e9,2) if size else None,freeGB=round(free/1e9,2) if size else None,worstUsed=round(worst,2) if worst is not None else None,disk=disk,
        health=health,incomplete=incomplete,critical=critical,warnings=warning,coverage=round(100*known/total,1) if total else None,
        assessment=body['assessment'],action=issues[0]['action'] if issues else None,
        categories=sorted({a for f in issues for a in f['categories']}),components=sorted({f['Component'] for f in issues}),
        alarms=sorted(alarms),maintenance=any(f['priority']<=3 for f in issues))
