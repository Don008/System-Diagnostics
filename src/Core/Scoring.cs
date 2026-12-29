static class Scoring
{
    public static readonly string[] Hardware=["CPU","RAM","GPU","Storage","Hardware"];
    public static readonly string[] Software=["Network","Windows","Events"];
    public static readonly string[] All=[..Hardware,..Software];
    public static bool Tested(Finding r)=>r.Severity=="PASS"||Analysis.Alert(r);
    public static (int Known,int Total) Coverage(Scan scan,params string[] keys)
    {
        var rows=scan.Rows.Where(r=>keys.Length==0||keys.Contains(r.Component)).ToList();
        return (rows.Count(Tested),rows.Count(r=>Tested(r)||Analysis.Gap(r)));
    }
    // No invented penalty for an unreadable sensor. Suppress a score that could imply a clean bill of health.
    public static double? Component(Scan scan,string key)
    {
        var rows=scan.Rows.Where(r=>r.Component==key).ToArray();
        if(key=="Storage"&&rows.Any(DiskPolicy.Exhausted))return 0;
        if(rows.Any(r=>Analysis.Gap(r)||r.Issue.StartsWith("Disabled •"))||!rows.Any(Tested))return null;
        if(key=="CPU"&&!rows.Any(r=>r.Issue=="CPU thermal headroom °C"&&Tested(r)))return null;
        if(key=="CPU"&&!rows.Any(r=>r.Issue=="CPU temperatures °C"&&System.Text.RegularExpressions.Regex.IsMatch(r.Value,@"Name=(?![^|]*(?:Margin|Distance))[^|]*\|\s*Value=[1-9]\d?(?:\.\d+)?(?:,|$)")||r.Issue=="CPU package / core °C"&&double.TryParse(r.Value,out var t)&&t is >0 and <150))return null;
        if(key=="Storage"&&!rows.Any(r=>Tested(r)&&(r.Source==DiskPolicy.Source||r.Source=="SMART"||r.Source=="smartctl"&&r.Issue.EndsWith(" smart_status"))))return null;
        if(key=="Events")rows=rows.GroupBy(r=>r.Issue.Split(" • ")[0])
            .Select(g=>g.OrderByDescending(r=>r.Severity=="CRITICAL"?2:Analysis.Alert(r)?1:0).First()).ToArray();
        return Math.Max(0,100-20*rows.Count(r=>r.Severity=="WARNING")-80*rows.Count(r=>r.Severity=="CRITICAL"));
    }
    public static double? Mean(Scan scan,params string[] keys)
    {
        if(keys.Length==0)return null;
        if(keys.Contains("Storage")&&scan.Rows.Any(r=>r.Component=="Storage"&&r.Severity=="CRITICAL"))return 0;
        var scores=new List<double>();
        foreach(var key in keys){
            // Hardware inventory alone is context. It cannot add points or hide a failed chassis check.
            if(key=="Hardware"&&!scan.Rows.Any(r=>r.Component==key&&(Tested(r)||Analysis.Gap(r))))continue;
            if(Component(scan,key) is not double value)return null;
            scores.Add(value);
        }
        if(scores.Count==0)return null;
        bool overall=All.All(keys.Contains);
        if(overall&&scan.Rows.Any(Analysis.Gap))return null;
        if(scan.Rows.Any(r=>(overall||keys.Contains(r.Component))&&r.Severity=="CRITICAL"))return Math.Min(20,Math.Round(scores.Average()));
        if(overall&&scan.Rows.Any(r=>Analysis.Alert(r)&&!All.Contains(r.Component)))return null;
        return Math.Round(scores.Average());
    }
    public static string State(Scan scan,params string[] keys)
    {
        var rows=scan.Rows.Where(r=>All.All(keys.Contains)||keys.Contains(r.Component));
        return rows.Any(r=>r.Severity=="CRITICAL")?"CRITICAL":rows.Any(Analysis.Alert)?"WARNING":Mean(scan,keys)==null?"Partial":"Healthy";
    }
    public static string Ratio(Scan scan,params string[] keys){
        var (n,total)=Coverage(scan,keys);
        return total==0?"N/A":$"{n}/{total}";
    }
    public static string Describe(Scan s)
    {
        string Display(double? v)=>v.HasValue?v+"/100":"N/A";
        string Summary(string label,string[] keys)=>$"{label} {Display(Mean(s,keys))} • {State(s,keys)} • {Ratio(s,keys)} assessed";
        var values=new[]{"CPU","RAM","Storage","GPU","Network","Windows","Events"}.Select(c=>c+" "+(Component(s,c)?.ToString()??"N/A"));
        return $"Overall {Display(Mean(s,All))} • {State(s,All)} • Check coverage {Ratio(s)}\n"+
            Summary("Hardware",Hardware)+"\n"+Summary("Software",Software)+"\n"+string.Join("   |   ",values)+
            "\nN/A means insufficient evidence. Gaps are neither passes nor failures.";
    }
}


