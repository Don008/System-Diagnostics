static class Analysis
{
    public static bool Alert(Finding r)=>r.Severity is "WARNING" or "CRITICAL";
    public static bool Gap(Finding r)=>r.Severity is "UNKNOWN" or "NOT TESTED" or "NOT SUPPORTED";
    public static bool Relevant(Finding r)=>Alert(r)||Gap(r)||r.Issue.StartsWith("Disabled")||r.Issue.StartsWith("Optional maps")||r.Issue.Contains("Downloaded Maps Manager");
    public static bool Replace(Finding r)=>r.Component=="Storage"&&r.Severity=="CRITICAL"&&
        (r.Source=="SMART"&&r.Value=="Failure predicted"||r.Source=="smartctl"&&r.Issue.EndsWith("smart_status"));
    public static string Assess(Scan s)
    {
        var rows=s.Rows;
        if(rows.Any(DiskPolicy.Exhausted))return "Critical • Requires hardware replacement • "+DiskPolicy.Immediate;
        if(rows.Any(r=>Diagnosis.Replacement(r).StartsWith("Replacement required")))return "Requires hardware replacement • Verify the reported read-only and degraded NVMe device before returning it to writable service.";
        if(rows.Any(r=>r.Source==DiskPolicy.Source&&r.Severity=="CRITICAL"))return "Critical • Back up immediately and investigate the physical disk condition.";
        if(rows.Any(Replace))return "Requires hardware replacement • Drive failure prediction. Verify backups and confirm the serial number with vendor diagnostics before replacement.";
        if(rows.Any(r=>r.Severity=="CRITICAL"||r.Severity=="WARNING"&&(r.Component is "Windows" or "Storage" or "GPU"||r.Issue.Contains("WHEA"))))
            return "Requires maintenance • Verify the reported condition and its current impact before any change.";
        if(Diagnosis.Ram(s))
           
            return "Requires hardware upgrade review • Sustained paging and low available RAM. Exclude leaks and confirm across representative workloads before purchasing.";
        if(rows.Any(Alert)||rows.Any(r=>r.Issue.StartsWith("Disabled")))
            return "Requires monitoring • Review recurrence, current service impact and intended device configuration. Recheck after a representative workload.";
        if(s.Type is not ("Full" or "Quick")||Scoring.Mean(s,Scoring.All)==null) return "Insufficient diagnostic information • Collect a complete scan and check unavailable providers.";
        return "Healthy • No issues detected in the observed scope. This cannot predict future failures.";
    }
    public static string Detail(Finding r)
    {
        var issue=r.Issue;
        bool gap=Gap(r),critical=r.Severity=="CRITICAL",replace=Replace(r);
        string category=gap?"Coverage gap":issue.StartsWith("Disabled")?"Software configuration":
            r.Component=="Events"?(System.Text.RegularExpressions.Regex.IsMatch(issue,"WHEA|Disk|Display|nvlddmkm|MemoryDiagnostics|StorPort")?"Hardware or driver • unresolved":"Software or infrastructure"):
            r.Component=="Storage"&&issue.Contains("free %")?"Capacity":r.Component switch{
            "Storage" or "Hardware"=>"Hardware or I/O path","GPU"=>"Device or driver","RAM" or "CPU"=>"Resource demand or capacity",_=>"Software or configuration"};
        string operating=gap?"Unknown until verified":critical?"Avoid critical workloads. Protect data and arrange immediate review.":
            "Conditional • continue only if required functions are stable. Monitor recurrence.";
        var cause=r.Cause=="N/A"?"Undetermined from this evidence":r.Cause;
        var action=Diagnosis.Next(r);
        return $"Problem   {issue}\nComponent   {r.Component} • {category}\nEvidence   {r.Evidence}\nExpected   {r.Expected}\nProbable cause   {cause}\nSeverity   {r.Severity}\nOperation   {operating}\nTroubleshooting   {action}\nReplacement   {Diagnosis.Replacement(r)}\nConfidence   {(gap?"Unknown":replace?"High for reported failure prediction":r.Component=="Events"?"High for event occurrence, low for unresolved cause":"Moderate for observation, cause requires confirmation")}";
    }
}
#if !CENTRAL_AGENT
public partial class Shell
{
    void Review(string key)
    {
        if(scan.Rows.Count==0){page.Children.Add(Label("Run or load a scan to review evidence."));page.Children.Add(Btn("Run Quick Scan",()=>Start("Quick")));return;}
        page.Children.Add(Label(scan.Summary));
        page.Children.Add(Label(Analysis.Assess(scan),20));
        page.Children.Add(Label(Scoring.Describe(scan)));
        var relevant=scan.Rows.Where(Analysis.Relevant).OrderBy(x=>x.Severity=="CRITICAL"?0:Analysis.Alert(x)?1:Analysis.Gap(x)?3:2);
        foreach(var r in relevant){
            var h=Label($"{r.Severity}   {r.Component} / {r.Issue}");
            h.Foreground=r.Severity=="CRITICAL"?Ink("#EB4055"):Analysis.Alert(r)?Ink(dark?"#FFBB67":"#9A4A00"):Foreground;
            page.Children.Add(new Expander{Header=h,IsExpanded=key=="Issue Analysis"&&Analysis.Alert(r),Foreground=Foreground,Content=Label(Analysis.Detail(r)),Margin=new(4),Background=Ink(dark?"#203451":"#FFFFFF")});
        }
        if(!relevant.Any())page.Children.Add(Label("No actionable findings in the loaded result."));
    }
}
#endif
