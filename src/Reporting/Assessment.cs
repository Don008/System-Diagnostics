sealed partial class Dashboard
{
    IEnumerable<Finding> Decisions=>Diagnosis.Review(s);
    string Risk=>s.Count("CRITICAL")>0?"High • immediate review":s.Count("WARNING")>0?"Review service impact":s.OverallScore==null?"Uncertain":"Low in observed scope";
    void Assessment(){
        Page("Executive machine assessment","01   DECISION");
        var rows=Decisions.ToArray();
        var top=rows.FirstOrDefault(r=>Diagnosis.Priority(r)<5);
        string Status(string[] keys)=>Scoring.State(s,keys);
        string perf=s.Rows.Any(r=>r.Source=="Workload"||r.Issue=="Sustained utilization"&&Analysis.Alert(r))?"Review demand":
            s.Rows.Count(r=>r.Issue=="Sustained utilization"&&r.Severity=="PASS")==2?"CPU and RAM below limits":"Insufficient samples";
        Card(36,155,722,154);
        T(55,175,"OVERALL CONDITION",12,Blue,true);
        var state=Analysis.Assess(s).Split(" • ",2);
        T(55,199,state[0],24,Navy,true,678);
        int y=241;
        foreach(var l in Wrap(state.Last(),673,14).Take(3)){T(55,y,l,14,Sub);y+=18;}
        (string,string)[] tiles=[("Hardware",Status(Scoring.Hardware)),("Software",Status(Scoring.Software)),("Performance",perf),("Storage",State("Storage")),("Operational risk",Risk),("Checks assessed",Scoring.Ratio(s)+" • hardware "+s.HardwareCoverage)];
        for(int i=0;i<tiles.Length;i++){
            var (name,value)=tiles[i];int x=36+i%3*246,topY=326+i/3*104;
            Card(x,topY,230,90);T(x+16,topY+16,name,13,Sub,true);
            T(x+16,topY+42,value,17,Color(value)==Gray?Navy:Color(value),true,198);
        }
        Card(36,541,722,257,"Decisions for IT management");
        y=593;
        void Pair(string k,string v){T(54,y,k,14,Sub,true);T(257,y,v,14,Navy,false,478);y+=39;}
        Pair("Hardware replacement",rows.FirstOrDefault(r=>Diagnosis.Matches(r,2)) is {} f?Diagnosis.Replacement(f):rows.Any(r=>r.Component=="Storage"&&Analysis.Gap(r))?"Unknown • verify physical disks":"No purchase justified by the collected evidence");
        Pair("Hardware upgrade",rows.Any(r=>Diagnosis.Matches(r,3))?"Validate sustained constraints before sizing":"No hardware upgrade established by this scan");
        Pair("Software repair",rows.Any(r=>Diagnosis.Matches(r,4))?"Investigate current symptoms before approving repair":"No confirmed repair requirement");
        Pair("Preventive maintenance",rows.Any(r=>r.Source=="Capacity rule")?"Restore free space and review growth":rows.Any(Analysis.Gap)?"Complete missing checks and verify backup coverage":"Maintain routine checks");
        Pair("Observation window",$"{s.Samples.Count} performance samples • "+(s.Seconds>0?$"{s.Seconds:F1} seconds elapsed":"duration unavailable"));
        Box(36,817,722,235,Tint);T(55,838,"RECOMMENDED NEXT ACTION",12,Blue,true);
        T(55,870,top==null?"No outstanding action recorded":$"P{Diagnosis.Priority(top)}   /   {top.Component}   /   {ShortIssue(top)}",18,Navy,true,676);
        y=906;
        foreach(var l in Wrap(top==null?(s.Rows.Count==0?"Collect a baseline before making changes.":"Retain this baseline and review changes at the next scheduled check."):Diagnosis.Lead(top),665,15).Take(4)){T(55,y,l,15);y+=20;}
        T(55,1013,"Partial coverage limits the diagnosis. Historical events require confirmation of current impact.",13,Sub,false,671);
    }

    // Shared wrapped rows for decisions, procedures and evidence. A continuation always repeats its title.
    void Panels(string title,string section,IEnumerable<(string heading,string color,string body)> cards){
        int y=1100;
        foreach(var (heading,color,body) in cards){
            var lines=Wrap(body,673,13);
            foreach(var chunk in lines.Chunk(47)){
                int h=61+chunk.Length*17;
                if(y+h>1061){Page(title,section);y=155;}
                Card(36,y,722,h);Box(36,y,5,h,color,2);
                T(55,y+13,heading,15,color,true,677);
                int pos=y+40;
                foreach(var line in chunk){T(55,pos,line,13,Text,false,676);pos+=17;}
                y+=h+11;
            }
        }
    }
    IEnumerable<(string,string,string)> Inventory(){
        var reviewed=Decisions.ToHashSet();
        foreach(var r in s.Rows.Where(r=>!reviewed.Contains(r))){
            string label=r.Issue switch{
                "Win32_BaseBoard"=>"Motherboard","Win32_BIOS"=>"BIOS and firmware","Win32_DiskDrive"=>"Disk and firmware","Win32_SCSIController"=>"Storage controller",
                "Win32_NetworkAdapter"=>"Network adapter","Win32_Fan" or "Win32_TemperatureProbe"=>"Cooling","OS / build / uptime"=>"Windows","NIC drivers"=>"Network driver","Win32_Processor"=>"Processor",
                "Win32_PhysicalMemory"=>"Memory module","Registered applications"=>"Installed application",_=>r.Source switch{
                    "Win32_VideoController"=>"Display device","PowerSupply"=>"Power supply","Get-PhysicalDisk" when r.Value.StartsWith("DeviceId=")=>r.Issue,
                    "Services"=>"Windows service","NVIDIA-SMI XML"=>"GPU temperature",_=>null}};
            if(label==null)continue;
            foreach(var line in r.Value.Split('\n',StringSplitOptions.RemoveEmptyEntries)){
                var display=r.Issue switch{
                    "Win32_NetworkAdapter"=>Field(line,"Name")+" • "+(Number(Field(line,"Speed")) is double bps?$"{bps/1e6:F0} Mbps":"speed unavailable"),
                    "Win32_PhysicalMemory"=>Field(line,"DeviceLocator")+" • "+Num(Number(Field(line,"Capacity"))/1073741824)+" GiB • "+Field(line,"ConfiguredClockSpeed")+" MT/s",
                    "Win32_DiskDrive"=>Field(line,"Model")+" • "+Field(line,"FirmwareRevision"),
                    _ when r.Source=="Win32_VideoController"=>r.Issue+" • driver "+Field(line,"DriverVersion")+" • code "+Field(line,"ConfigManagerErrorCode"),
                    _=>line};
                var condition=Analysis.Gap(r)?"Unverified":r.Source=="NVIDIA-SMI XML"&&r.Severity=="INFORMATION"?"Below thermal review limit":r.Severity=="INFORMATION"?"Inventory only":r.Severity;
                yield return ($"{label}   /   {condition}",Color(r.Severity)==Gray?Blue:Color(r.Severity),display+(r.Expected=="N/A"?"":"\nExpected • "+r.Expected));
            }
        }
    }
    void Purchases(){
        var hardware=Decisions.Where(r=>Scoring.Hardware.Contains(r.Component)||Diagnosis.Matches(r,2)).ToArray();
        var replacement=hardware.Select(r=>($"{r.Component}   /   {Diagnosis.Replacement(r)}",Analysis.Alert(r)?Color(r.Severity):Navy,
            $"{r.Issue} • {r.Value}\n"+(Analysis.Gap(r)?Diagnosis.Next(r):Analysis.Alert(r)?r.Cause+" • "+Diagnosis.Next(r):"This observation alone does not establish a component failure.")));
        Panels("Hardware replacement recommendations","04   DECISIONS",replacement.DefaultIfEmpty(("Insufficient evidence",Gray,"No verified hardware failure evidence available.")));
        var upgrades=new List<(string,string,string)>();
        foreach(var (part,key,benefit,check) in new[]{("CPU","CPU %","Shorter compute tasks","socket, BIOS, cooling and power"),("RAM","RAM %","Less paging","slot, ECC, speed and board limits"),("GPU","GPU %","Faster rendering","driver, VRAM, PCIe, power and clearance"),("Storage","Disk %","More growth reserve","interface, controller, redundancy and backup"),("Network","Network MiB/s","More transfer headroom","NIC, cable and switch speed")}){
            var candidates=Decisions.Where(r=>r.Component==part&&Diagnosis.Matches(r,3)).ToList();var finding=candidates.FirstOrDefault();
            var stats=s.Rows.FirstOrDefault(r=>r.Component=="Performance"&&r.Issue==key)?.Value??NA;
            var advice=finding!=null?string.Join(" ",candidates.Select(r=>r.Action).Distinct()):(part=="Storage"&&s.Rows.Any(r=>r.Source=="Capacity rule")?"Restore free space first. Measure growth before sizing expansion.":"Keep the current configuration pending representative evidence of a service limitation.");
            upgrades.Add((part+"   /   "+(finding==null?"P5 • No purchase justified":"P2 • Validate bottleneck"),finding==null?Navy:Amber,
              $"{key} • {stats}\n{advice}\nPotential benefit • {benefit}. Verify {check}."));
        }
        upgrades.Add(("Evidence standard",Blue,(s.Representative?"Marked representative by the operator.":"The operator has not confirmed a representative workload.")+" Validate service targets, demand and configuration in the component inventory before buying hardware. GPU utilization cannot establish VRAM exhaustion."));
        Panels("Hardware upgrade recommendations","05   CAPACITY",upgrades);
    }
    static string ShortIssue(Finding a)=>a.Component=="Events"?string.Join(" / ",a.Issue.Split(" • ").Take(2)):a.Issue;
    IEnumerable<IGrouping<(int Priority,string Component,string Action,Procedure Procedure),Finding>> ActionGroups()=>Decisions.Where(r=>Diagnosis.Priority(r)<5).GroupBy(r=>(Diagnosis.Priority(r),r.Component,Diagnosis.Next(r),Procedure.For(r)));
    void Actions(){
        ComponentTable(true);
        var groups=ActionGroups();
        Panels("Corrective action plan","06   PRIORITIES",groups.Select(group=>{
            var r=group.First();var p=group.Key.Procedure;
            return ($"P{group.Key.Priority}   /   {r.Component}   /   {group.Count()} findings",Analysis.Alert(r)?Color(r.Severity):Blue,
                string.Join(" • ",group.Select(ShortIssue).Distinct())+
                "\n"+p.Steps(r)+"\nBenefit • "+p.Benefit(r));
        }).DefaultIfEmpty(("P5   /   No corrective work indicated",Blue,"Retain the baseline and review new evidence.")));
    }
    void Finish(){
        Panels("Incomplete diagnostic checks","11   COVERAGE",Decisions.Where(Analysis.Gap).Select(r=>($"{r.Component}   /   {r.Severity}   /   {r.Source}",Gray,r.Issue+" • "+r.Value+"\n"+Diagnosis.Next(r))));
        Panels("Final IT engineer conclusion","12   HANDOVER",new[]{
            ("Machine findings",Navy,Diagnosis.Summary(s)),
            ("Operating decision",Blue,Risk+". "+(Decisions.FirstOrDefault(r=>Diagnosis.Priority(r)<5) is {} first?Procedure.Operation(first):"Keep a baseline and monitor changes.")),
            ("Verification",Teal,"Record approved changes and repeat the same checks under comparable conditions. Confirm the affected function has recovered. An absent result cannot prove resolution."),
            ("Priority guide",Sub,"P1 • Immediate attention     P2 • Investigate soon     P3 • Planned maintenance\nP4 • Monitor recurrence     P5 • No action required for this observation")});
    }
}





