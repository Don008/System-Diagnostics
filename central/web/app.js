'use strict'
const $=s=>document.querySelector(s), content=$('#content'), notice=$('#notice')
const val=v=>v==null||v===''||Array.isArray(v)&&!v.length?'N/A':Array.isArray(v)?v.join(', '):String(v)
const e=x=>val(x).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;').replaceAll("'","&#39;")
const colors={Healthy:'#078267',Warning:'#ce790b',Critical:'#c03651',Incomplete:'#899caf',Pending:'#4468b7'}
const topics=['Hardware replacement','Hardware upgrades','Disk failure risk','Low storage','RAM bottlenecks','CPU bottlenecks','GPU problems','Overheating','Windows corruption','Application crashes','Driver issues','Preventive maintenance','Incomplete diagnostics']
const pages=['Fleet overview','All machines','Budget planning',...topics]
const keys='name company location domain ips serial model os cpu ramGB ramPct cpuPct capacityGB freeGB disk gpu cpuC gpuC critical warnings coverage health assessment action at version deployment seen uuid mac manufacturer kind asset'.split(' ')
const labels='Machine|Company|Location|Domain|IP address|Serial|Model|Operating system|CPU|RAM GiB|RAM %|CPU %|Volume GB|Free GB|Disk health|GPU|CPU °C|GPU °C|Critical|Warnings|Coverage %|Health|Assessment|Next action|Last scan|Agent|Deployment|Contact|Hardware UUID|MAC|Manufacturer|Type|GLPI'.split('|')
let machines=[],trends=[],issues,role,page=pages[0],current,sort='name',dir=1,shown=[]
let orgs=[],sites=[]
async function api(path,data,blob=false){
 const headers={}
 const response=await fetch('/api/'+path,data?{method:'POST',headers:{...headers,'Content-Type':'application/json','X-Diagnostics':'1'},body:JSON.stringify(data)}:{headers})
 if(!response.ok){
 const info=await response.json().catch(()=>({}))
 throw Error(typeof info.detail==='string'?info.detail:'Request failed ('+response.status+'). Check access and input.')
}
 return blob?response.blob():response.json()
}
window.addEventListener('unhandledrejection',ev=>notice.textContent=ev.reason.message)
function options(items){return items.map(x=>'<option>'+e(x)+'</option>').join('')}
function table(rows,fields,titles=fields,sortable=false){
 return '<div class=table><table><thead><tr>'+titles.map((v,i)=>'<th '+(sortable?'data-key="'+fields[i]+'"':'')+'>'+e(v)+'</th>').join('')+'</tr></thead><tbody>'+rows.map(r=>'<tr>'+fields.map(k=>'<td>'+(k==='name'&&r.id?'<button data-id="'+e(r.id)+'">'+e(r[k])+'</button>':k==='health'?'<strong class="'+e(r[k])+'">'+e(r[k])+'</strong>':e(r[k]))+'</td>').join('')+'</tr>').join('')+'</tbody></table></div>'
}
function cards(obj){return '<div class=cards>'+Object.entries(obj).map(([k,v])=>'<article>'+e(k)+'<b class="'+(Object.hasOwn(colors,k)?k:'')+'">'+e(v)+'</b></article>').join('')+'</div>'}
function count(a,key){const o=new Map();for(const r of a){let k=val(key(r));o.set(k,(o.get(k)||0)+1)}return [...o]}
function chart(title,body){return '<article><h3>'+e(title)+'</h3>'+(body||'<p>Insufficient data</p>')+'</article>'}
function bars(title,items){
 let m=Math.max(1,...items.map(x=>x[1]))
 return chart(title,items.map(([k,v])=>'<div class=row><span>'+e(k)+'</span><span>'+e(v)+'</span></div><svg viewBox="0 0 300 9"><rect width="300" height="7" rx="3" fill="#eef3fa"/><rect width="'+300*v/m+'" height="7" rx="3" fill="#2c70b6"/></svg>').join(''))
}
function health(rows){
 let offset=0,body=''
 for(const [k,n] of count(rows,r=>r.health)){
 const pct=n/rows.length*100
 body+='<circle r="46" cx="71" cy="75" pathLength="100" fill="none" stroke="'+colors[k]+'" stroke-width="16" stroke-dasharray="'+pct+' 100" stroke-dashoffset="'+(-offset)+'"><title>'+e(k)+' '+n+'</title></circle>';offset+=pct}
 return chart('Overall machine health',rows.length?'<svg viewBox="0 0 300 150">'+body+'<text x="71" y="79" text-anchor="middle">'+rows.length+' total</text>'+Object.entries(colors).map(([k,c],i)=>'<circle cx="161" cy="'+(27+i*24)+'" r="5" fill="'+c+'"/><text x="173" y="'+(31+i*24)+'">'+k+'  '+rows.filter(r=>r.health===k).length+'</text>').join('')+'</svg>':'')
}
function line(title,points){
 const valid=points.filter(p=>Number.isFinite(p[1]))
 if(!valid.length)return chart(title,'')
 let max=Math.max(1,...valid.map(p=>p[1])),x=i=>points.length===1?145:35+245*i/(points.length-1),y=v=>121-98*v/max
 let body='<svg viewBox="0 0 310 153"><path d="M32 18V121H290" fill="none" stroke="#afc2db"/><text x="0" y="22">'+max.toFixed(1)+'</text><text x="12" y="123">0</text>'
 points.forEach(([date,v],i)=>{
 if(!Number.isFinite(v))return
 if(i&&Number.isFinite(points[i-1][1]))body+='<line x1="'+x(i-1)+'" y1="'+y(points[i-1][1])+'" x2="'+x(i)+'" y2="'+y(v)+'" stroke="#1876be" stroke-width="2"/>'
 body+='<circle cx="'+x(i)+'" cy="'+y(v)+'" r="4" fill="#087b68"><title>'+e(date)+' • '+v.toFixed(2)+'</title></circle>'})
 return chart(title,body+'<text x="32" y="144">'+e(points[0][0].slice(0,16))+'</text><text x="290" text-anchor="end" y="144">'+e(points.at(-1)[0].slice(0,16))+'</text></svg>'+(valid.length===1?'<p>One observation • no trend</p>':''))
}
function overview(a){
 const n=fn=>a.filter(fn).length,cat=k=>n(r=>r.categories.includes(k))
 let ids=new Set(a.map(r=>r.id)),month=new Map()
 for(const r of trends.filter(t=>ids.has(t.device))){
 const k=r.month.slice(0,7)
 if(!month.has(k))month.set(k,[])
 month.get(k).push(r)}
 function series(k){return [...month].map(([date,group])=>{let v=group.map(r=>r[k]).filter(Number.isFinite);return [date,k==='failure'?group.filter(r=>r.failure).length:v.length?v.reduce((x,y)=>x+y)/v.length:null]})}
 const distribution=k=>count(a,r=>r[k]==null?'N/A':r[k]<50?'< 50%':r[k]<80?'50–79%':r[k]<95?'80–94%':'95% and over')
 return '<div class=row><h2>Fleet status</h2><small>'+a.length+' ENDPOINTS IN VIEW</small></div>'+cards({'Registered':a.length,Healthy:n(r=>r.health==='Healthy'),Warning:n(r=>r.health==='Warning'),Critical:n(r=>r.health==='Critical'),Offline:n(r=>r.offline),Incomplete:n(r=>r.incomplete),'Replacement review':cat(topics[0]),'Upgrade review':cat(topics[1]),Maintenance:n(r=>r.maintenance),'Pending scan':n(r=>!r.at)})+
 '<h2>Endpoints needing review</h2>'+table(a.filter(r=>r.health!=='Healthy'||r.offline).slice(0,8),['name','company','location','health','coverage','critical','warnings','action'],['Machine','Company','Site','Status','Coverage %','Critical','Warnings','Next action'])+'<div class=charts>'+health(a)+bars('Company health',count(a,r=>val(r.company)+' • '+r.health))+bars('Location health',count(a,r=>val(r.location)+' • '+r.health))+
 bars('Hardware flags • review required',topics.slice(0,8).map(k=>[k,cat(k)]))+bars('Storage • fullest volume',distribution('worstUsed'))+bars('RAM utilization',distribution('ramPct'))+
 line('CPU utilization • monthly %',series('cpu'))+line('GPU temperature • monthly °C',series('gpu'))+line('Monthly failure predictions • machines',series('failure'))+line('Check coverage • monthly %',series('coverage'))+
 bars('Operating systems',count(a,r=>r.os))+bars('Agent deployment',count(a,r=>r.deployment+' • '+val(r.version)))+'</div>'
}
function filtered(){
 let q=$('#query').value.toLowerCase()
 return machines.filter(r=>(!q||keys.some(k=>val(r[k]).toLowerCase().includes(q)))&&[...document.querySelectorAll('#filters select')].every(o=>!o.value||(o.id==='components'?r.components.includes(o.value):val(r[o.id])===o.value))&&(!$('#from').value||r.at&&r.at.slice(0,10)>=$('#from').value)&&(!$('#to').value||r.at&&r.at.slice(0,10)<=$('#to').value))
}
async function display(){

 notice.textContent='';current=null;shown=filtered()
 $('h1').textContent=page
 document.querySelectorAll('nav button').forEach(b=>b.classList.toggle('active',b.textContent===page))
 if(page===pages[0])content.innerHTML=overview(shown)
 else if(page===pages[1]){
 shown.sort((a,b)=>dir*val(a[sort]).localeCompare(val(b[sort]),undefined,{numeric:true}))
 content.innerHTML='<h2>'+shown.length+' machines</h2>'+table(shown,keys,labels,true)
 }else if(page===pages[2])await budget()

 else if(page==='Administration'){
 content.innerHTML='<button id=invite>Issue one-time enrollment</button><h2>Audit history</h2>'+table(await api('audit'),['at','actor','event','target'])
 $('#invite').onclick=async()=>{let name=prompt('Expected endpoint label');if(name){let r=await api('invite',{name});notice.textContent='Store securely. Valid for 24 hours. ID '+r.id+' • ticket '+r.ticket}}
 }else{
 issues??=await api('issues')
 let index=new Map(shown.map(x=>[x.id,x]))
 let list=issues.filter(x=>index.has(x.id)&&x.f.categories.includes(page)).map(x=>({...index.get(x.id),...x.f}))
 shown=[...new Map(list.map(r=>[r.id,r])).values()]
 content.innerHTML='<h2>'+list.length+' findings • verify before purchasing</h2>'+table(list,['name','company','location','Component','Issue','Value','Expected','Source','Cause','action','priority','replacement','upgrade','Confidence','verify'])
 }
}
function comparison(changes){
 if(!changes)return '<p>No earlier scan of the same type.</p>'
 const rows=Object.entries(changes.delta).map(([key,v])=>({metric:key,change:(v>0?'+':'')+v}))
 return '<h2>Changes since '+e(changes.before.at.slice(0,16))+' UTC</h2><p>Percentage changes are in points. Different workloads can change utilization. Missing findings do not prove resolution.</p>'+
 table(rows,['metric','change'])+['added','absent'].map(k=>'<details><summary>'+changes[k].length+(k==='added'?' newly observed':' no longer observed')+'</summary><pre>'+e(changes[k].map(a=>a.join(' • ')).join('\n'))+'</pre></details>').join('')
}
async function detail(id,scan=''){
 const d=machines.find(r=>r.id===id)
 if(!d.at){notice.textContent='Awaiting first scan';return}
 const {report:r,history:h,changes}=await api('machine/'+id+(scan?'?scan='+scan:''))
 current=id;shown=[d];$('h1').textContent=d.name
 const i=h.findIndex(x=>x.id===r.scan.Id),metrics=['health','coverage','cpuPct','ramPct','gpuC','freeGB','warnings','critical']
 let body='<button id=back>← Back</button> <button data-export="individual">Latest PDF</button> '+(d.link?'<a href="'+e(d.link)+'">GLPI #'+e(d.asset)+'</a>':'')+
 '<h2>'+e(r.assessment)+'</h2><article><pre>'+e(r.conclusion)+'</pre></article><h2>Scan history</h2><select id=history>'+h.map(x=>'<option value="'+e(x.id)+'" '+(x.id===r.scan.Id?'selected':'')+'>'+e(x.at)+' • '+e(x.summary.health)+'</option>').join('')+'</select>'+
 table([h[i],changes?.before].filter(Boolean).map(x=>({...x.summary,at:x.at})),['at',...metrics])+comparison(changes)+'<div class=charts>'+['CPU %','RAM %','GPU °C','Disk latency ms'].map(k=>line(k,r.scan.Samples.map(p=>[p.Time,p.Values[k]]))).join('')+'</div><h2>Evidence and corrective actions</h2>'+
 r.decisions.map(f=>'<details><summary>P'+e(f.priority)+' • '+e(f.Component)+' / '+e(f.Issue)+'</summary><pre>'+e([f.Value,'Expected • '+f.Expected,'Source • '+f.Source,'Possible cause • '+f.Cause,f.action,f.verify,f.replacement,f.upgrade,'Confidence • '+f.Confidence].join('\n'))+'</pre></details>').join('')+
 '<h2>Inventory and measurements</h2>'+table(r.scan.Rows,['Component','Issue','Value','Source','Severity'])
 content.innerHTML=body
 $('#history').onchange=ev=>detail(id,ev.target.value);$('#back').onclick=display
 if(role!=='reader'){
 content.insertAdjacentHTML('afterbegin','<form id=override><select name=company><option value="">From domain</option>'+options(orgs)+'</select><select name=location><option value="">From network</option>'+options(sites)+'</select><button>Set both overrides</button></form>')
 $('#override').onsubmit=async ev=>{ev.preventDefault();let data=new FormData(ev.target);await api('manage/'+id+'/classify',{company:data.get('company')||null,location:data.get('location')||null});await load()}
 }
 if(role==='admin'){
 content.insertAdjacentHTML('beforeend','<button id=revoke>Revoke agent</button>')
 $('#revoke').onclick=async()=>{if(confirm('Revoke this agent credential?')){await api('manage/'+id+'/revoke',{});await load()}}
 }
}
async function budget(){
 let b=await api('budget'),index=new Map(shown.map(d=>[d.id,d])),parts=['RAM','SSD','Failed disk','GPU','Complete machine']
 let list=b.items.filter(x=>index.has(x.device)).map(x=>({...index.get(x.device),...x,state:x.confirmed?'Confirmed':'Provisional'}))
 let grouped=new Map()
 for(const x of list){let k=JSON.stringify([x.company,x.location,x.component,x.priority,x.fy,x.state]);let a=grouped.get(k)||{...x,count:0,total:0};a.count++;a.total=x.inr==null?null:a.total+Number(x.inr);grouped.set(k,a)}
 content.innerHTML='<p>Administrator-reviewed plans only • one unit per device, component and financial year. Missing prices remain uncosted.</p>'+cards(Object.fromEntries(parts.map(p=>[p,list.filter(x=>x.component===p&&x.confirmed).length])))+
 table([...grouped.values()],['company','location','component','priority','fy','state','count','total'],['Company','Site','Item','Priority','FY start','Decision','Units','INR'])+
 '<h2>Procurement register</h2>'+table(list,['name','reason','component','fy','state','inr'])+'<h2>Unit prices</h2>'+table(b.prices,['component','inr'])
 if(role!=='admin')return
 content.insertAdjacentHTML('beforeend','<form id=price><select name=component>'+options(parts)+'</select><input required type=number min=0 step=.01 name=inr placeholder="Unit price INR"><button>Set price</button></form><form id=buy><select name=device required>'+shown.map(r=>'<option value="'+e(r.id)+'">'+e(r.name)+'</option>').join('')+'</select><select name=component>'+options(parts)+'</select><input required type=number name=fy placeholder="FY start year"><input required type=number min=1 max=5 name=priority placeholder="Priority"><input name=reason required placeholder="Evidence and rationale"><label><input name=confirmed type=checkbox>Confirmed</label><button>Save plan</button></form>')
 for(let form of [$('#price'),$('#buy')])form.onsubmit=async ev=>{ev.preventDefault();let x=Object.fromEntries(new FormData(form));if(x.device)await api('manage/'+x.device+'/purchase',{...x,fy:+x.fy,priority:+x.priority,confirmed:!!x.confirmed});else await api('price',{...x,inr:+x.inr});budget()}
}
async function load(){
 issues=null;let fleet=await api('fleet');machines=fleet.machines;role=fleet.role;orgs=fleet.companies;sites=fleet.sites;trends=await api('trends')
 $('#who').textContent='INFRASTRUCTURE OPERATIONS   /   '+role.toUpperCase()
 $('nav').innerHTML=[...pages,...(role==='admin'?['Administration']:[])].map(k=>'<button>'+k+'</button>').join('')
 $('#filters').innerHTML='<input id=query placeholder="Search fleet">'+['company','location','domain','kind','manufacturer','model','health','components'].map(k=>'<select id="'+k+'"><option value="">All • '+k+'</option>'+options([...new Set(machines.flatMap(r=>r[k]||[]))].sort())+'</select>').join('')+'<label>Latest scan from <input type=date id=from></label><label> to <input type=date id=to></label>'
 $('#filters').oninput=display
 $('#exports').innerHTML=['pdf','xlsx','csv','html','zip'].map(k=>'<button data-export="'+k+'">'+(k==='zip'?'Bulk PDFs':k.toUpperCase())+'</button>').join('')
 await display()
}
document.onclick=async ev=>{
 let b=ev.target
 if(b.closest('nav')&&b.tagName==='BUTTON'){page=b.textContent;await display()}
 if(b.dataset.key){dir=sort===b.dataset.key?-dir:1;sort=b.dataset.key;await display()}
 if(b.dataset.id)await detail(b.dataset.id)
 if(b.dataset.export){
 let fmt=b.dataset.export
 if(!shown.length){notice.textContent='No selected endpoints';return}
 let file=await api('export/'+fmt,{ids:shown.map(r=>r.id)},true),a=document.createElement('a')
 a.href=URL.createObjectURL(file);a.download='Diagnostics-'+(current||'fleet')+'.'+(fmt==='individual'?'pdf':fmt);a.click();setTimeout(()=>URL.revokeObjectURL(a.href),30000)
 }
}
$('#refresh').onclick=load
load()
