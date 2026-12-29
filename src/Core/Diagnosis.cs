using System.Text.RegularExpressions;

static class Diagnosis
{
    public static bool Sustained(Scan s,Func<Dictionary<string,double?>,bool> test){
        var a=s.Samples;
        return a.Count>=11&&(a[^1].Time-a[0].Time).TotalMinutes>=5&&
            a.Zip(a.Skip(1),(x,y)=>(y.Time-x.Time).TotalSeconds).All(t=>t is >0 and <=35)&&
            a.Count(x=>test(x.Values))>=.9*a.Count;
    }
    public static bool Ram(Scan s)=>s.Representative&&Sustained(s,d=>d.GetValueOrDefault("RAM %")>=90&&
        d.GetValueOrDefault("RAM available MiB") is >=0 and <256&&d.GetValueOrDefault("Pages input/s")>=50);
    public static void Evaluate(Scan s){
        void Add(Finding r){
            if(!s.Rows.Any(x=>x.Issue==r.Issue&&x.Source==r.Source))s.Rows.Add(r with{Time=s.Started.AddSeconds(s.Seconds)});
        }
        foreach(var disk in s.Rows.Where(r=>Regex.IsMatch(r.Issue,@"^[A-Za-z]:$")).ToArray()){
            long Bytes(string field)=>long.TryParse(Regex.Match(disk.Value,@"\b"+field+@"=(\d+)\b").Groups[1].Value,out var n)?n:-1;
            long total=Bytes("Size"),free=Bytes("FreeSpace");
            if(total<=0||free<0||free>total)continue;
            int target=Math.Clamp(s.FreeTarget,10,40);
            var needed=Math.Ceiling(total*target/100m)-free;
            if(needed<=0)continue;
            string issue=disk.Issue+" free %";
            var old=s.Rows.FirstOrDefault(x=>x.Issue==issue&&x.Source=="Win32_LogicalDisk");
            if(old!=null)s.Rows.Remove(old);
            Add(new("Storage",issue,$"{100m*(total-free)/total:F2}% occupied • {free/1e9:F2} GB free of {total/1e9:F2} GB","Capacity rule","WARNING",$"At least {target}% free","Allocated space exceeds the reserve policy. File ownership is unknown",
                $"Free at least {Math.Ceiling(needed/10000000m)/100:F2} GB on {disk.Issue} to reach {target}% free. Review large categories with owners and archive approved data only.","Calculated from volume bytes"));
        }
        foreach(var r in s.Rows.Where(x=>x.Source.StartsWith("Integrity")&&x.Severity=="INFORMATION").ToArray()){
            var text=r.Value;
            bool corrupt=Regex.IsMatch(text,@"(?i)found integrity violations|component store is (?:repairable|corrupt)|component store cannot be repaired");
            bool clean=Regex.IsMatch(text,@"(?i)did not find any integrity violations|no component store corruption detected");
            if(!clean||corrupt)Add(new("Windows",r.Issue+" interpretation",corrupt?"Integrity violation reported":"Output requires manual interpretation","Integrity review",corrupt?"WARNING":"UNKNOWN","Explicit clean result","Review original result and servicing logs","Verify the command result and affected files before approving any repair"));
        }
        if(Sustained(s,d=>d.GetValueOrDefault("Disk %")>=95&&d.GetValueOrDefault("Disk latency ms")>=30&&d.GetValueOrDefault("Disk queue")>=2))
            Add(new("Storage","Sustained I/O contention","At least 90% of samples over five or more minutes exceeded activity, latency and queue thresholds","Workload","WARNING","Review at 95% activity, 30 ms and queue 2 together","Possible workload or path contention","Identify competing processes and repeat the same workload after scheduling changes"));
        if(Ram(s))Add(new("RAM","Sustained paging pressure","At least 90% of samples over five or more minutes with RAM >=90%, available <256 MiB and page input >=50/s","Workload","WARNING","Adequate headroom","Working set, mapped files or a leak","Check private bytes and page reads. Size compatible RAM for peak working set plus reserve only if legitimate demand persists"));
        if(s.Representative)
            foreach(var metric in s.Samples.SelectMany(x=>x.Values.Keys).Distinct().Where(k=>k.EndsWith(" VRAM %")||k.EndsWith(" link %"))){
                if(!Sustained(s,d=>d.GetValueOrDefault(metric) is >=90 and <=100))continue;
                bool gpu=metric.EndsWith(" VRAM %");
                Add(new(gpu?"GPU":"Network",metric,"At least 90% in 90% of samples for five or more minutes","Workload","WARNING","Review saturation and service targets",
                    gpu?"Allocation pressure or caching":"Throughput near negotiated rate",
                    gpu?"Check eviction and task delays. Trial more compatible VRAM only if the working set is constrained.":"Verify the negotiated rate, packet errors and switch load. Trial a faster compatible end-to-end link only if demand is constrained."));
            }
        foreach(var key in new[]{"CPU","GPU"})if(s.Representative&&Sustained(s,d=>d.GetValueOrDefault(key+" %") is >=95 and <=100))
            Add(new(key,"Sustained engine demand","At least 95% busy in 90% of samples for five or more minutes","Workload","WARNING","Workload completes within service target","Compute demand, scheduling or throttling","Measure task completion time and check clocks and cooling. Trial a faster compatible processor only if throughput misses its target"));
    }
    public static string Replacement(Finding r){
        if(r.Source==DiskPolicy.Source&&Analysis.Gap(r))return "Insufficient evidence • manual verification required";
        if(r.Source=="smartctl"&&r.Severity=="PASS")return "Overall SMART flag only. Refer to physical disk assessment.";
        if(DiskPolicy.Exhausted(r))return "Replacement required • exhausted SSD endurance";
        if(Analysis.Replace(r))return "Replacement recommended after identity confirmation";
        if(r.Component=="Storage"&&r.Severity=="CRITICAL"&&r.Source=="smartctl"&&r.Issue.Contains("NVMe critical warning")&&r.Cause.Contains("Media read-only")&&r.Cause.Contains("Reliability degraded"))
            return "Replacement required for writable service after device verification";
        if(r.Severity=="CRITICAL"&&(r.Source=="Storage prediction"||r.Issue.Contains("Device stopped")||r.Issue.StartsWith("RAID •")||r.Source=="smartctl")||
            r.Component=="Events"&&r.Issue.Contains("WHEA")&&Regex.IsMatch(r.Value,@"count (?:[2-9]|\d{2,})\b"))
            return "Replacement may be required after verification";
        return Analysis.Gap(r)||r.Issue.StartsWith("Disabled")?"Insufficient evidence":"No replacement currently justified";
    }
    public static string Upgrade(Finding r)=>r.Source=="Workload"&&r.Component!="Storage"?"Conditional capacity review":"No upgrade established";
    public static string[] Filters=["All issues","Immediate attention","Hardware replacement","Hardware upgrade","Software repair","Configuration changes","Preventive maintenance","Further investigation","No action required"];
    public static IEnumerable<Finding> Review(Scan s)=>s.Rows.Where(r=>Analysis.Relevant(r)||r.Severity=="PASS"||r.Source=="NVIDIA-SMI XML"||r.Issue=="Multiple gateway adapters")
        .OrderBy(r=>Priority(r)).ThenBy(r=>r.Component=="Events"?1:0).ThenBy(r=>r.Issue.StartsWith("Application Error")?0:1).ThenBy(r=>r.Component);
    public static int Priority(Finding r)=>r.Source==DiskPolicy.Source&&r.Issue.EndsWith("Monitor endurance")?4:r.Severity switch{"CRITICAL"=>1,"WARNING"=>r.Component=="Events"&&!Regex.IsMatch(r.Value,@"count (?:[2-9]|\d{2,})\b")?4:2,"PASS"=>5,_=>Analysis.Gap(r)||r.Issue.StartsWith("Disabled")||r.Issue=="Multiple gateway adapters"?3:5};
    public static bool Matches(Finding r,int filter)=>filter switch{
        1=>Priority(r)==1,2=>Replacement(r).StartsWith("Replacement"),3=>Upgrade(r).StartsWith("Conditional"),
        4=>Analysis.Alert(r)&&r.Component is "Events" or "Windows",5=>r.Issue.StartsWith("Disabled")||r.Issue.Contains("gateway"),
        6=>r.Component is "Storage" or "Hardware" or "CPU"&&Priority(r)<5,7=>Analysis.Gap(r)||Priority(r)==4,8=>Priority(r)==5,_=>true};
    public static string Next(Finding r){
        if(r.Source==DiskPolicy.Source&&r.Action!="N/A")return r.Action;
        if(r.Issue.StartsWith("Application Error")&&Analysis.Alert(r))return "Match the crashes to Windows Error Reporting and recent driver or application changes. Check whether the affected task still fails before changing software.";
        if(r.Issue.Contains("WindowsUpdateClient")&&Analysis.Alert(r))return "Check Windows Update history for a later success on the same package. Confirm pending restarts and compare the installed version before planning remediation.";
        if(r.Issue.Contains("Kernel-Power")&&Analysis.Alert(r))return "Check shutdown records, crash dumps and power events before attributing the interruption to a supply fault.";
        if(Priority(r)==5)return "Retain as a baseline. No change indicated by this check.";
        if(r.Issue.StartsWith("Disabled"))return "Confirm intended assignment with the owner before enabling any device.";
        if(r.Issue.Contains("gateway"))return "Check route metrics and confirm that redundant gateways are intentional.";
        if(r.Source.StartsWith("Integrity"))return "Run the selected verification as administrator. A clean result applies only to its scope. Review violations in CBS or DISM logs. Inconclusive output requires follow-up.";
        if(Analysis.Gap(r)&&r.Source is "SMART" or "smartctl" or "StorageReliabilityCounter")return "Physical media health is unconfirmed. Check authorized access, controller pass-through and OEM drive diagnostics.";
        if(Analysis.Gap(r)&&r.Component=="CPU")return "Verify an approved running CPU sensor provider and processor labels. Thermal safety remains unknown.";
        return r.Action=="N/A"?"Verify provider permissions and applicability, then collect fresh evidence.":r.Action;
    }
    public static string Lead(Finding r){
        if(r.Component!="Events")return Next(r);
        var pieces=r.Issue.Split(" • ");
        var count=Regex.Match(r.Value,@"\bcount (\d+)").Groups[1].Value;
        if(pieces.Length<3||count.Length==0)return Next(r);
        return $"{pieces[2]} • {count} occurrences in {r.Source}. "+Next(r);
    }
    public static string Summary(Scan s){
        var rows=Review(s).ToList();
        var lines=new List<string>{$"{s.Computer} • {Analysis.Assess(s)}"};
        foreach(var r in s.Rows.Where(r=>r.Source=="Win32_LogicalDisk"&&Regex.IsMatch(r.Issue,@"^[A-Za-z]:$"))){
            if(rows.Any(a=>a.Issue==r.Issue+" free %"))continue;
            if(long.TryParse(Regex.Match(r.Value,@"\bSize=(\d+)").Groups[1].Value,out var size)&&size>0&&long.TryParse(Regex.Match(r.Value,@"\bFreeSpace=(\d+)").Groups[1].Value,out var free)&&free<=size)
                lines.Add($"{r.Issue} is {100m*(size-free)/size:F2}% occupied and meets the {Math.Clamp(s.FreeTarget,10,40)}% free-space target.");
        }
        foreach(var r in rows.Where(r=>r.Issue=="Sustained utilization"))lines.Add($"{r.Component} utilization • {r.Value}. "+(r.Severity=="PASS"?"Below the sustained warning rule during this window.":"Review sustained demand."));
        foreach(var r in rows.Where(r=>r.Source=="Capacity rule"))lines.Add(r.Value+". "+r.Action);
        var gpu=rows.Where(r=>r.Source=="NVIDIA-SMI XML"&&r.Severity=="INFORMATION").ToArray();
        if(gpu.Length>0)lines.Add($"GPU readings below the configured review limit ({gpu.Length}) • "+string.Join(", ",gpu.Select(x=>x.Value.Split('•')[0]))+". This covers temperature only.");
        foreach(var r in rows.Where(r=>r.Issue.StartsWith("Disabled")))lines.Add((r.Issue.Split(" • ").ElementAtOrDefault(2)??r.Issue)+" is disabled. Confirm the intended device assignment.");
        foreach(var r in rows.Where(r=>r.Issue.StartsWith("Application Error")&&Analysis.Alert(r)).Take(3))
            lines.Add(r.Issue+" • "+Regex.Match(r.Value,@"count \d+").Value+" in "+r.Source+". Match the fault with application and driver changes.");
        foreach(var r in rows.Where(r=>Matches(r,2)||Matches(r,3)).Take(5))lines.Add(r.Issue+" • "+(Matches(r,2)?Replacement(r):Next(r)));
        if(rows.Any(r=>Analysis.Gap(r)&&r.Source is "SMART" or "smartctl"))lines.Add("Physical drive health remains unverified.");
        if(rows.Any(r=>Analysis.Gap(r)&&r.Component=="CPU"))lines.Add("Processor telemetry is incomplete. Verify the sensor provider.");
        if(rows.Any(r=>Analysis.Gap(r)&&r.Source.StartsWith("Integrity")))lines.Add("Windows integrity requires verification.");
        if(!rows.Any(DiskPolicy.Exhausted)&&rows.Any(r=>r.Component=="Storage"&&Analysis.Gap(r)))lines.Add("Storage replacement decisions require verification of missing physical disk evidence.");
        else if(!rows.Any(r=>Matches(r,2)))lines.Add("The evidence does not justify replacing hardware.");
        if(rows.FirstOrDefault(r=>Priority(r)<5) is {} first)lines.Add("Next • "+Lead(first));
        return string.Join("\n",lines);
    }
}




