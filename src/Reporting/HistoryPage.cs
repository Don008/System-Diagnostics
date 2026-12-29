sealed partial class Dashboard
{
    void HistoryPage(){
        Page("Benchmark and history","10   COMPARISON");
        var profile=s.Bench;
        bool Comparable(Scan o){
            if(o.Type!=s.Type||o.Rows.Any(r=>r.Issue=="Collection unavailable")||s.Rows.Any(r=>r.Issue=="Collection unavailable"))return false;
            if(profile!=null)return o.Bench?.Profile==profile.Profile&&o.Bench.Protocol==profile.Protocol;
            if(s.Type is not ("Quick" or "Full"))return false;
            string Hardware(Scan a)=>string.Join(";",a.Rows.Where(r=>r.Issue is "Win32_ComputerSystem" or "Win32_PhysicalMemory" or "Win32_DiskDrive"||r.Issue=="Win32_Processor"&&r.Value.StartsWith("Name=")).Select(r=>r.Value.Split(" | LoadPercentage=")[0]));
            return Hardware(o)==Hardware(s)&&o.Rows.Where(r=>r.Source=="Integrity").Select(r=>r.Issue).SequenceEqual(s.Rows.Where(r=>r.Source=="Integrity").Select(r=>r.Issue));
        }
        var prior=history.Where(o=>Comparable(o)&&o.Bench!=null&&profile!=null&&o.Bench.Profile==profile.Profile&&o.Bench.Protocol==profile.Protocol).LastOrDefault();
        var prev=prior?.Bench;
        var series=history.Where(o=>Comparable(o)&&
            (profile!=null?o.Bench?.Protocol==profile.Protocol&&o.Bench.Profile==profile.Profile:
             o.Rows.Any(r=>r.Issue=="Win32_BIOS"&&Field(r.Value,"SerialNumber")!=NA&&Field(r.Value,"SerialNumber")==Field(Row("Win32_BIOS"),"SerialNumber"))&&
             o.Rows.Where(r=>r.Component=="Events").Select(r=>r.Source).Distinct().Order().SequenceEqual(s.Rows.Where(r=>r.Component=="Events").Select(r=>r.Source).Distinct().Order())&&
             !o.Rows.Any(r=>r.Issue=="Collection unavailable")&&o.Rows.Any(r=>r.Source=="Win32_PnPEntity")&&s.Rows.Any(r=>r.Source=="Win32_PnPEntity")))
             .TakeLast(11).Append(s).ToArray();
        Card(36,155,722,122,"Comparison eligibility");
        T(54,198,prev==null?"Insufficient data for a matched benchmark":"Matched workload   /   "+prior.Started.ToString("g"),19,prev==null?Gray:Blue,true);
        T(54,235,profile==null?"This scan measures activity. Performance rates require two completed benchmarks.":profile.Protocol,13,Sub,false,672);
        var dates=series.Select(o=>o.Started.ToString("MM-dd HH:mm")).ToArray();
        double?[] HistoryValues(string k)=>series.Select(o=>o.Samples.Select(a=>a.Values.GetValueOrDefault(k)).Average()).ToArray();
        Plot(36,293,353,205,"Health history","/ 100",dates,"At least two comparable scans are required.",new Trace("Calculated",Blue,series.Length>1?series.Select(a=>Mean(a,All)).ToArray():[]));
        Plot(405,293,353,205,"Temperature history","°C",dates,"No comparable sensor history.",new Trace("CPU",Teal,series.Length>1?HistoryValues("CPU °C"):[]),new Trace("GPU",Purple,series.Length>1?HistoryValues("GPU °C"):[]));
        string[] names=["CPU","RAM","Disk","GPU"];
        string[] keys=["CPU %","RAM %","Disk MiB/s","GPU %"];
        for(int i=0;i<4;i++){
            int x=36+i%2*369,y=514+i/2*207;
            Card(x,y,353,191,names[i]+" comparison");
            var metrics=profile?.Metrics.Where(m=>i==2?m.Key.EndsWith("MiB/s")&&!m.Key.StartsWith("RAM"):m.Key.StartsWith(names[i])).ToArray()??[];
            if(metrics.Length==0){
                var data=Read(keys[i]).Values;
                T(x+17,y+50,"Measured activity   /   "+keys[i],13,Sub,true);
                T(x+17,y+80,Stats(data),13,Text,false,316);
                Line(x+18,y+116,x+334,y+116);
                T(x+17,y+140,"Benchmark   •   Insufficient data",14,Gray,true);
            }else{
                int top=y+46;
                foreach(var m in metrics){
                    double? before=prev!=null&&prev.Metrics.TryGetValue(m.Key,out double b)?b:null;
                    var max=Math.Max(.01,Math.Max(m.Value,before??0));
                    T(x+16,top,m.Key,11,Text,true,136);
                    Bar(x+157,top+2,75,before/max,Gray,6);
                    Bar(x+157,top+12,75,m.Value/max,Blue,6);
                    End(x+336,top,Num(before)+" / "+F(m.Value),11,Text,true,96);
                    if(before>0)End(x+336,top+13,((m.Value/before.Value-1)*100).ToString("+0.0;-0.0;0")+"%",10,m.Value<before?Amber:Blue);
                    top+=33;
                }
            }
        }
        Box(36,935,722,121,Tint,12);
        T(54,952,"Performance change",17,Navy,true);
        string change=prev==null?"Insufficient data for a degradation assessment.":profile.Metrics.Any(m=>prev.Metrics.TryGetValue(m.Key,out var v)&&v>0&&m.Value<v)?"Lower measured rate. Repeat under the same conditions before diagnosing a slowdown.":"No measured rate decline in common metrics.";
        T(54,986,change,14,Text,false,670);
        T(54,1018,"Grey = previous   /   Blue = current   •   Only matching hardware profiles and test protocols qualify.",12,Sub,false,673);
    }
}
