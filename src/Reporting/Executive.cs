using System.Text.RegularExpressions;
sealed partial class Dashboard
{
    static string Field(string line,string name){
        var match=Regex.Match(line??"","(?:^|\\|\\s*|,\\s*)"+Regex.Escape(name)+@"=([^|\r\n]*)");
        return match.Success&&match.Groups[1].Value.Trim().Length>0?match.Groups[1].Value.Trim():NA;
    }
    static double? Number(string value)=>double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:null;
    string Row(string issue)=>s.Rows.FirstOrDefault(r=>r.Issue==issue)?.Value??NA;
    static string[] Components=["CPU","RAM","GPU","Storage","Network","Windows"];
    static string[] All=>Scoring.All;
    static double? Score(Scan a,string component)=>Scoring.Component(a,component);
    static double? Mean(Scan a,params string[] keys)=>Scoring.Mean(a,keys);
    string State(params string[] keys)=>Scoring.State(s,keys);
    void Gauge(double x,double y,double radius,string label,double? value,string state,string color=null,string unit="",double max=100){
        var col=color??Color(state);
        double stroke=radius*.19;
        Arc(x,y,radius,-.37,.74,"#E5EDF5",stroke);
        if(value.HasValue)Arc(x,y,radius,-.37,.74*Math.Clamp(value.Value/max,0,1),col,stroke,label+" · "+Num(value)+unit);
        Mid(x,y-radius*.42,Num(value)+(value.HasValue?unit:""),radius*.53,Text,true,radius*1.6);
        Mid(x,y+radius*.2,state,12,col,true,radius*1.7);
        Mid(x,y+radius+.08*radius,label,14,Text,true,radius*2.9);
    }
    void Donut(double x,double y,double radius,(string label,int count,string color)[] items,string unit,double legendX,double legendY,double legendWidth,double step=26){
        int total=items.Sum(o=>o.count);double start=0;
        Arc(x,y,radius,0,1,Border,16);
        for(int i=0;i<items.Length;i++){
            var (label,n,col)=items[i];var part=total==0?0:(double)n/total;
            Arc(x,y,radius,start,Math.Max(0,part-.003),col,16,label+" · "+n);start+=part;
            Dot(legendX,legendY+i*step+7,4,col);T(legendX+12,legendY+i*step,label,12,Text,false,legendWidth-46);
            End(legendX+legendWidth,legendY+i*step,n.ToString(),13,Text,true);
        }
        Mid(x,y-21,total.ToString(),24,Navy,true,radius*1.4);Mid(x,y+9,unit,11,Sub,true);
    }
    void Executive(){
        Page("What is working properly","02   OBSERVED CHECKS");
        var checks=s.Rows.Where(r=>r.Severity!="INFORMATION").ToArray();
        int count=checks.Length,unavailable=checks.Count(Analysis.Gap);
        (string title,string value,string col)[] stats=[("Total checks",count.ToString(),Blue),("Critical",s.Count("CRITICAL").ToString(),Red),("Warnings",s.Count("WARNING").ToString(),Amber),("Passed",s.Count("PASS").ToString(),Green),("Scan duration",s.Seconds>0?$"{s.Seconds:F1} s":NA,Navy)];
        for(int i=0;i<5;i++){
            var x=36+i*147;Card(x,156,134,86);Box(x+14,172,6,13,stats[i].col,3);
            T(x+27,170,stats[i].title,13,Sub,true);T(x+14,191,stats[i].value,29,stats[i].col,true,109);
        }
        Card(36,258,722,228);
        Gauge(148,349,74,"Overall health",Mean(s,All),State(All));
        Line(260,285,260,458);
        var hw=Scoring.Hardware;var sw=Scoring.Software;
        Gauge(350,364,53,"Hardware",Mean(s,hw),State(hw));
        Gauge(506,364,53,"Software",Mean(s,sw),State(sw));
        Gauge(665,364,53,"Check coverage",count>0?Math.Round(100.0*(count-unavailable)/count):null,count>0?"Tested":NA,Blue,"%");
        Mid(397,459,$"Hardware {Scoring.Ratio(s,hw)} assessed   •   Software {Scoring.Ratio(s,sw)} assessed   •   N/A = insufficient evidence",12,Sub);
        Card(36,502,349,268,"Check outcomes");
        Donut(122,639,57,[("Passed",s.Count("PASS"),Green),("Warning",s.Count("WARNING"),Amber),("Critical",s.Count("CRITICAL"),Red),("Unknown¹",s.Count("UNKNOWN")+s.Count("NOT SUPPORTED"),Gray),("Not tested",s.Count("NOT TESTED"),"#AAB8CC")],"checks",212,580,149,27);
        T(53,737,"¹ Includes unsupported checks.",12,Sub);
        Card(400,502,358,268,"Component health");
        int j=0;foreach(string k in Components){
            var score=Score(s,k);string state=State(k);var y=551+j++*30;
            T(418,y,k,13,Text,true);Bar(489,y+5,147,score/100,Color(state),9,k+" · "+state+" · "+Num(score));
            End(676,y,Num(score),13,Text,true);End(740,y,state,11,Color(state),true,62);
        }
        T(418,737,"Only measured checks count as passes.",12,Sub);
        Card(36,786,722,150,"Machine profile");
        var sys=Row("Win32_ComputerSystem");
        void Pair(int x,int y,string title,string value){T(x,y,title,12,Sub,true);T(x+84,y,value,13,Navy,false,247);}
        Pair(53,831,"Computer",s.Computer);Pair(53,861,"Model",Field(sys,"Manufacturer")+"  "+Field(sys,"Model"));Pair(53,891,"Serial",Field(Row("Win32_BIOS"),"SerialNumber"));
        Pair(415,831,"Windows",Row("OS / build / uptime"));Pair(415,861,"Domain",Field(sys,"Domain"));Pair(415,891,"Technician",string.IsNullOrWhiteSpace(s.Technician)?NA:s.Technician);
        var advice=Analysis.Assess(s).Split(" • ",2);var hue=Color(advice[0]);
        Box(36,952,722,106,Tint,12);Box(36,952,6,106,hue,3);
        T(56,966,advice[0],19,hue,true);End(738,970,"PASSED CHECKS",11,Sub,true);
        int pos=996;foreach(var l in Wrap(s.Count("PASS")==0?"No passed checks recorded.":string.Join("   /   ",s.Rows.Where(r=>r.Severity=="PASS").Select(r=>r.Component+" • "+r.Issue.Split(" • ")[0])),668,14).Take(3)){T(56,pos,l,14);pos+=18;}
    }
}
