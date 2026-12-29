from domain import sites,companies
import csv,io,zipfile,html,json
from collections import Counter
from datetime import datetime,timezone
from xml.sax.saxutils import escape
import xlsxwriter
from reportlab.platypus import SimpleDocTemplate,Paragraph,Spacer,Table,TableStyle,PageBreak
from reportlab.lib.pagesizes import A4,landscape
from reportlab.lib.styles import getSampleStyleSheet
from reportlab.graphics.shapes import Drawing,Rect,String

cols="name company location domain ips mac serial uuid kind manufacturer model os cpu ramGB cpuPct ramPct capacityGB freeGB worstUsed disk gpu cpuC gpuC critical warnings coverage health assessment action at seen version deployment categories".split()
labels="Computer|Company|Location|Domain|IP|MAC|Serial|UUID|Type|Manufacturer|Model|OS|CPU|RAM GiB|CPU %|RAM %|Capacity GB|Free GB|Worst used %|Disk health|GPU|CPU °C|GPU °C|Critical|Warnings|Coverage %|Health|Assessment|Next action|Last scan UTC|Contact UTC|Version|Deployment|Categories".split('|')
palette={'Healthy':'#068264','Warning':'#B46609','Critical':'#BF3046','Incomplete':'#697891','Pending':'#345BA8'}
def val(v):
    if v is None or v=='':return 'N/A'
    if isinstance(v,list):return ', '.join(map(str,v)) or 'N/A'
    if isinstance(v,(int,float)):return v
    return str(v)
def values(row):return [val(row.get(k)) for k in cols]
def sheets(rows):
    yield 'All Machines',rows
    for name,category in [('Critical Machines','Critical'),('Hardware Replacement','Hardware replacement'),('Hardware Upgrades','Hardware upgrades'),('Storage Problems','Storage'),('RAM Problems','RAM'),('CPU Problems','CPU'),('GPU Problems','GPU'),('Windows Issues','Windows'),('Offline Machines','offline'),('Incomplete Diagnostics','Incomplete')]:
        yield name,[r for r in rows if category==r.get('health') or category in r.get('categories',[]) or category in r.get('components',[]) or category=='offline' and r['offline'] or category=='Incomplete' and r.get('incomplete')]
    for name in dict.fromkeys([*sites,*companies.values()]):yield name,[r for r in rows if name in (r.get('location'),r.get('company'))]
def workbook(rows,buf):
    book=xlsxwriter.Workbook(buf,{'in_memory':True,'strings_to_urls':False,'strings_to_formulas':False})
    head=book.add_format({'bg_color':'#112C4D','font_color':'white','bold':True})
    colors={k:book.add_format({'bg_color':v,'font_color':'white'}) for k,v in palette.items()}
    main=book.add_worksheet('Executive Summary')
    main.set_column(0,1,25);main.freeze_panes(1,0)
    main.write_row(0,0,['Health','Machines'],head)
    counts=Counter(r['health'] for r in rows)
    for i,k in enumerate(palette,1):main.write(i,0,k,colors[k]);main.write(i,1,counts[k])
    main.write_row(6,0,['Total',len(rows)],head)
    chart=book.add_chart({'type':'doughnut'})
    chart.add_series({'categories':['Executive Summary',1,0,5,0],'values':['Executive Summary',1,1,5,1],'points':[{'fill':{'color':c}} for c in palette.values()]})
    main.insert_chart('D2',chart)
    for name,group in sheets(rows):
        ws=book.add_worksheet(name);ws.freeze_panes(1,1);ws.set_column(0,len(cols)-1,21);ws.set_column(27,28,60)
        ws.write_row(0,0,labels,head)
        for i,r in enumerate(group,1):ws.write_row(i,0,values(r))
        ws.autofilter(0,0,max(1,len(group)),len(cols)-1)
        for k,fmt in colors.items():ws.conditional_format(1,26,max(1,len(group)),26,{'type':'cell','criteria':'==','value':'"'+k+'"','format':fmt})
    book.close()
def pdf(rows,report=None):
    buf=io.BytesIO()
    doc=SimpleDocTemplate(buf,pagesize=landscape(A4),leftMargin=34,rightMargin=34,topMargin=54,bottomMargin=38)
    styles=getSampleStyleSheet()
    def para(text,kind='BodyText'):return Paragraph(escape(str(val(text))),styles[kind])
    story=[para('Machine assessment' if report else 'Fleet health and recommended actions','Title')]
    counts=Counter(r['health'] for r in rows)
    g=Drawing(740,68);x=0
    for i,(name,color) in enumerate(palette.items()):
        w=735*counts[name]/len(rows)
        g.add(Rect(x,6,w,12,fillColor=color,strokeColor=None));x+=w
        g.add(String(i*148,34,f'{name if name!="Incomplete" else "Partial only"}   {counts[name]}',fillColor=color,fontSize=13))
    story.append(g)
    incomplete=sum(bool(r.get('incomplete')) for r in rows)
    story.append(para(f"Coverage gaps affect {incomplete} endpoints, including those with a higher severity. Offline endpoints: {sum(r['offline'] for r in rows)}."))
    story.append(Spacer(1,12))
    metrics=Drawing(740,92)
    for index,(key,label) in enumerate([('cpuPct','CPU use'),('ramPct','RAM use'),('worstUsed','Fullest volume'),('coverage','Check coverage')]):
        x=index*186
        valid=[r[key] for r in rows if isinstance(r.get(key),(int,float))]
        metrics.add(Rect(x,7,173,80,fillColor='#F1F6FB',strokeColor=None))
        metrics.add(String(x+10,67,label,fillColor='#285378',fontSize=11))
        if valid:
            pct=sum(valid)/len(valid)
            metrics.add(String(x+10,40,f'{pct:.1f}%',fillColor='#112C4D',fontSize=18))
            metrics.add(String(x+95,42,f'n = {len(valid)}',fillColor='#536B80',fontSize=10))
            metrics.add(Rect(x+10,19,151,7,fillColor='#D4E3F2',strokeColor=None))
            metrics.add(Rect(x+10,19,151*min(100,max(0,pct))/100,7,fillColor='#177587',strokeColor=None))
        else:metrics.add(String(x+10,37,'N/A',fillColor='#536B80',fontSize=15))
    story.extend([metrics,para('Averages use available readings from the latest scan of each selected machine. Missing readings are excluded.'),Spacer(1,12)])
    def table(data,width):
        t=Table([[para(x) for x in row] for row in data],colWidths=width,repeatRows=1,splitInRow=0)
        t.setStyle(TableStyle([('BACKGROUND',(0,0),(-1,0),'#BDD7F4'),('ROWBACKGROUNDS',(0,1),(-1,-1),['#F1F6FB','#FFFFFF']),('VALIGN',(0,0),(-1,-1),'TOP')]))
        story.append(t)
    table([['Computer','Company / site','Health','Coverage %','Assessment','Next action']]+[[r['name'],f"{val(r.get('company'))} / {val(r.get('location'))}",r['health'],r.get('coverage'),r.get('assessment'),r.get('action')] for r in rows],[102,106,76,74,180,210])
    if not report:
        story.extend([Spacer(1,10),para('Maintenance and procurement review','Heading2')])
        table([['Maintenance','Replacement review','Upgrade review','Low storage','Disk risk']]+[[sum(bool(r.get('maintenance')) for r in rows)]+[sum(k in r['categories'] for r in rows) for k in ('Hardware replacement','Hardware upgrades','Low storage','Disk failure risk')]],[125,185,168,130,140])
        story.append(para('Review counts are provisional. Confirm the affected device and workload before approving purchases.'))
    if report:
        story.extend([Spacer(1,14),para('Engineering conclusion','Heading2'),para(report['conclusion'])])
        story.extend([PageBreak(),para('Investigation and corrective actions','Heading2')])
        table([['Priority','Finding','Observed / expected','Possible cause','Action and verification']]+[[f"P{f['priority']}",f['Issue'],str(f['Value'])+' / '+str(f['Expected']),f['Cause'],f['action']+' '+f['verify']] for f in report['decisions'] if f['priority']<5],[58,144,171,155,220])
    stamp=datetime.now(timezone.utc).strftime('%Y-%m-%d %H:%M UTC')
    def page(c,d):
        c.setFillColor('#112C4D');c.rect(0,552,845,44,fill=1,stroke=0);c.setFillColor('white');c.drawString(38,568,'SYSTEM DIAGNOSTICS    /    CENTRAL DIAGNOSTICS');c.drawRightString(800,568,stamp);c.setFillColor('#112C4D');c.drawRightString(800,17,'Page '+str(d.page))
    doc.build(story,onFirstPage=page,onLaterPages=page)
    return buf.getvalue()
def generate(fmt,rows,c):
    buf=io.BytesIO()
    if fmt=='xlsx':workbook(rows,buf)
    elif fmt=='csv':
        text=io.StringIO();w=csv.writer(text);w.writerow(labels)
        for r in rows:w.writerow(["'"+x if isinstance(x,str) and x.lstrip().startswith(('=','+','-','@')) else x for x in values(r)])
        return text.getvalue().encode('utf-8-sig')
    elif fmt=='html':
        def line(items,tag):return '<tr>'+''.join(f'<{tag}>{html.escape(str(x))}</{tag}>' for x in items)+'</tr>'
        content=''.join(line(values(r),'td') for r in rows)
        return ("""<!doctype html><meta charset=utf-8><title>System Diagnostics Central</title><style>body{font:14px system-ui;color:#112c4d}th,h1{background:#112c4d;color:white}td,th,h1,input{padding:12px}tr:nth-child(even){background:#edf4fa}td{min-width:120px}</style><h1>SYSTEM DIAGNOSTICS / Fleet report</h1><input placeholder="Filter machines" oninput="for(const r of document.querySelectorAll('tbody tr'))r.hidden=!r.textContent.toLowerCase().includes(this.value.toLowerCase())"><table><thead>"""+line(labels,'th')+'</thead><tbody>'+content+'</tbody></table>').encode()
    elif fmt=='pdf':return pdf(rows)
    else:
        with zipfile.ZipFile(buf,'w',zipfile.ZIP_DEFLATED) as z:
            for r in rows:
                record=c.execute('select payload from scans where device=%s order by at desc limit 1',(r['id'],)).fetchone()
                data=pdf([r],record['payload'] if record else None)
                if fmt=='individual':return data
                z.writestr(r['id']+'.pdf',data)
    return buf.getvalue()

