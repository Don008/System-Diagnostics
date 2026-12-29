using System.Text.RegularExpressions;
sealed partial class Dashboard
{
    static int CountOf(Finding r)=>int.TryParse(Regex.Match(r.Value,@"\bcount (\d+)").Groups[1].Value,out var n)?n:0;
    void Windows(){
        Page("Windows and software","09   OPERATIONS");
        var events=s.Rows.Where(r=>r.Component=="Events"&&r.Issue.Contains(" • ID ")).ToList();
        var sys=Row("System daily errors and crashes").Split(';').Select(t=>t.Split(',')).ToArray();
        var apps=Row("Application daily errors and crashes").Split(';').Select(t=>t.Split(',')).ToArray();
        var days=sys.Length==30?sys:apps;
        var labels=days.Select(t=>t[0].Length==10?t[0][5..]:NA).ToArray();
        double?[] Series(string[][] rows,int column)=>rows.Length!=30?[]:rows.Select(r=>Number(r.ElementAtOrDefault(column))).ToArray();
        int crashes=events.Where(e=>e.Issue.StartsWith("Application Error • ID 1000 ")).Sum(CountOf);
        string period=events.FirstOrDefault()?.Source.Split(" • ").Last()??"selected window";
        Plot(36,155,353,212,"30 days  /  errors","count",labels,"This scan has grouped events only. Daily counts cannot be inferred.",new Trace("System",Blue,Series(sys,1)),new Trace("Apps",Teal,Series(apps,1)));
        Plot(405,155,353,212,"30 days  /  app crashes","count",labels,events.Count>0?$"{crashes} crash records in {period}. Daily timestamps unavailable.":"Daily crash records unavailable.",new Trace("Crashes",Purple,Series(apps,2)));
        if(days.Length==30){
            T(36,368,"Blank intervals indicate unavailable log coverage. Dates use MM-DD.",10,Sub);
        }
        Card(36,383,353,209,"Event severity");
        var levels=new[]{("Critical",Red),("Error",Amber),("Warning","#D9A344"),("Information",Blue)};
        if(events.Sum(CountOf)>0)Donut(118,498,51,levels.Select((l,i)=>(l.Item1,events.Where(e=>e.Value.StartsWith("Level "+(i+1)+" ")).Sum(CountOf),l.Item2)).ToArray(),"records",205,450,160,27);
        else Mid(211,487,"N/A  /  No grouped records",14,Gray);
        T(54,560,"Retrieved records only   •   "+period,12,Sub);
        Card(405,383,353,209,"Hardware event categories");
        var groups=new[]{("WHEA","WHEA"),("Storage","Disk|Ntfs|StorPort|storahci|stornvme"),("Graphics","^Display|nvlddmkm"),("Memory","MemoryDiagnostics")};
        var counts=groups.Select(k=>events.Where(r=>Regex.IsMatch(r.Issue.Split(" • ")[0],k.Item2,RegexOptions.IgnoreCase)&&!r.Value.StartsWith("Level 4")).Sum(CountOf)).ToArray();
        for(int i=0;i<4;i++){
            var y=431+i*30;T(422,y,groups[i].Item1,13);
            Bar(510,y+5,175,(double)counts[i]/Math.Max(1,counts.Max()),Amber);
            End(735,y,events.Count>0?counts[i].ToString():NA,13,Sub,true);
        }
        T(422,560,"Observed errors and warnings only.",12,Sub);
        void Top(int x,string key,string label,string unit,double divisor){
            var all=Row("Top processes • "+key).Split('\n').Take(10).Select(r=>(name:Field(r,"Name"),n:Number(Field(r,key))/divisor)).Where(t=>t.n!=null).ToArray();
            Card(x,608,353,298,label);End(x+334,624,unit,12,Sub,true);
            if(all.Length==0){T(x+18,668,NA);return;}
            int y=654;
            foreach(var t in all){
                T(x+18,y,t.name,12,Text,false,139);
                Bar(x+162,y+4,103,t.n/Math.Max(.001,all.Max(o=>o.n)??1),x==36?Blue:Teal,8,t.name+" · "+Num(t.n)+" "+unit);
                End(x+334,y,Num(t.n),12,Text,true,64);y+=21;
            }
            T(x+18,879,$"Top {all.Length} captured   /   "+(x==36?"sum across logical CPUs":"private working set"),11,Sub);
        }
        Top(36,"PercentProcessorTime","CPU by process","%",1);Top(405,"WorkingSetPrivate","RAM by process","MiB",1048576);
        int disabled=s.Rows.Count(r=>r.Issue.StartsWith("Disabled"));
        int faults=s.Rows.Count(r=>r.Source=="Win32_PnPEntity"&&Analysis.Alert(r));
        int services=s.Rows.Count(r=>r.Source=="Win32_Service"&&Analysis.Alert(r));
        var integrity=s.Rows.Where(r=>r.Source.StartsWith("Integrity")).ToArray();
        string[][] summary=[["Device status",s.Rows.Any(r=>r.Source=="Win32_PnPEntity"&&!Analysis.Gap(r))?$"{faults} faults • {disabled} disabled":NA,"PnP status codes"],["Failed services",s.Rows.Any(r=>r.Source=="Win32_Service"&&!Analysis.Gap(r))?services+" flagged":NA,"Automatic services"],["OS integrity",integrity.Any(r=>!Analysis.Gap(r))?"Review output":"Not assessed","SFC / DISM"]];
        for(int i=0;i<3;i++){
            int x=36+245*i;Card(x,922,232,134,summary[i][0]);T(x+17,973,summary[i][1],17,Gray,true,201);T(x+17,1012,summary[i][2],13,Sub);
        }
    }
}
