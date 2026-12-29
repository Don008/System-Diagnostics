sealed partial class Dashboard
{
    string Interactive(){
        var html=new StringBuilder("""
<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'">
<title>System Diagnostics | System Health and Diagnostic Report</title>
<style>
*{box-sizing:border-box}body{margin:0;background:#eaf0f7;color:#173451;font:15px 'Segoe UI',sans-serif}header{position:sticky;top:0;background:#102946;color:white;z-index:3;display:flex;align-items:center;justify-content:center;gap:12px;padding:14px;flex-wrap:wrap}
button,select{font:inherit;border:1px solid #a4b6ce;border-radius:7px;background:white;color:#173451;padding:8px 12px;cursor:pointer}button:hover{background:#d0edfa}
main{max-width:980px;margin:auto;padding:16px}.sheet,#evidence{background:white;border-radius:14px;box-shadow:0 6px 25px #183e6812;overflow:hidden;margin-bottom:18px;scroll-margin-top:92px}svg{display:block;width:100%;font-family:'Segoe UI',sans-serif}
svg circle:hover,svg rect:has(title):hover,svg polyline:has(title):hover{opacity:.74;cursor:crosshair}
#evidence{padding:26px}details{border-bottom:1px solid #dce5ef;padding:15px 0;overflow-wrap:anywhere}summary{cursor:pointer;font-weight:600}p{white-space:pre-wrap;line-height:1.55}summary b{display:inline-block;font-size:12px;min-width:128px}.CRITICAL{color:#bc3245}.PASS{color:#087b60}.WARNING{color:#af5900}.filters{display:flex;gap:12px;flex-wrap:wrap;align-items:center}
body.night{background:#0b182b;color:#e1eaf4}.night #evidence{background:#152b46}.night .sheet{background:#152b46}.night svg [fill="#FFFFFF"]:not(text){fill:#152b46}.night svg [fill="#F2F6FB"],.night svg [fill="#E8EFF6"]{fill:#223f61}.night svg text{fill:#ebf4fc}.night svg text[fill="#AF5900"]{fill:#ffc675}.night svg text[fill="#BC3245"]{fill:#ff94a8}.night svg text[fill="#087B60"]{fill:#54deb8}.night svg [stroke="#DCE5EF"]{stroke:#355270}.night summary b{color:#b4d9fd}.night .WARNING{color:#ffbf69}.night .CRITICAL{color:#ff9095}.night .PASS{color:#69efc9}
#tip{position:fixed;max-width:320px;pointer-events:none;background:#112c4d;color:#fff;border-radius:8px;padding:9px 13px;z-index:4;overflow-wrap:anywhere}
@page{size:A4 portrait;margin:0}@media print{header,#evidence,#tip{display:none}main,body{margin:0;padding:0;background:white}.sheet,.night .sheet{filter:none;border-radius:0;margin:0;box-shadow:none;width:210mm;height:296.8mm;break-after:page;print-color-adjust:exact}body.night svg [fill="#FFFFFF"]:not(text){fill:white}body.night svg text{fill:revert-layer} .sheet:last-of-type{break-after:auto}svg{height:100%}}
</style><header><b>SYSTEM DIAGNOSTICS</b><select id="jump" aria-label="Report page"></select><button id="issues">Filter findings</button><button id="theme">Dark / light</button><button id="print">Print PDF</button></header><main>
""");
        foreach(var sheet in sheets)html.Append(sheet).Append("</svg></section>");
        html.Append("<article id='evidence'><h2>Diagnostic evidence</h2><div class='filters'>");
        void Select(string id,IEnumerable<string> values){
            html.Append($"<select id='{id}' aria-label='{id}'><option value=''>All {id}</option>");
            foreach(var v in values.Distinct().Order())html.Append($"<option>{E(v)}</option>");
            html.Append("</select>");
        }
        Select("severities",s.Rows.Select(r=>r.Severity));Select("components",s.Rows.Select(r=>r.Component));
        html.Append("<button id='expand'>Expand / collapse</button><output id='total'></output></div>");
        foreach(var r in s.Rows.OrderByDescending(Analysis.Alert)){
            var text=Analysis.Relevant(r)||r.Issue=="Multiple gateway adapters"?Procedure.Detail(r):r.Value;
            html.Append($"<details data-severity='{E(r.Severity)}' data-component='{E(r.Component)}'><summary><b class='{E(r.Severity)}'>{E(r.Severity)}</b> {E(r.Component)} / {E(r.Issue)}</summary><p>{E(text)}</p><small>{E(r.Source)} · {r.Time:g}</small></details>");
        }
        return html.Append("""
</article></main><div hidden id="tip"></div><script>
let wasDark=false;window.onbeforeprint=()=>{wasDark=document.body.classList.contains('night');document.body.classList.remove('night')};window.onafterprint=()=>document.body.classList.toggle('night',wasDark);
const el=id=>document.getElementById(id),pages=[...document.querySelectorAll('.sheet')],rows=[...document.querySelectorAll('details')];
pages.forEach((p,i)=>el('jump').add(new Option((i+1)+'  '+p.getAttribute('aria-label'),i)));
el('jump').onchange=e=>pages[e.target.value].scrollIntoView();
el('issues').onclick=()=>el('evidence').scrollIntoView();
el('theme').onclick=()=>document.body.classList.toggle('night');el('print').onclick=()=>window.print();
function update(){let count=0;for(const r of rows){r.hidden=!!((el('severities').value&&r.dataset.severity!==el('severities').value)||(el('components').value&&r.dataset.component!==el('components').value));if(!r.hidden)count++}el('total').value=count+' results'}
el('severities').onchange=el('components').onchange=update;update();
el('expand').onclick=()=>{const show=rows.some(r=>!r.hidden&&!r.open);rows.forEach(r=>{if(!r.hidden)r.open=show})};
const tip=el('tip');document.addEventListener('pointermove',e=>{const t=e.target.querySelector(':scope > title');tip.hidden=!(t&&e.target.closest('svg'));if(!tip.hidden){tip.textContent=t.textContent;tip.style.left=Math.max(5,Math.min(innerWidth-tip.offsetWidth-6,e.clientX+14))+'px';tip.style.top=Math.max(5,Math.min(innerHeight-tip.offsetHeight-6,e.clientY+16))+'px'}});
</script></html>
""").ToString();
    }
}
