static class Tests
{
    public static int Run()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Engine.Home = path;
        var s = new Scan { Type = "SAMPLE", Rows = [new("Storage", "<script>", "=1", "Fixture", "UNKNOWN")] };
        var example = new Scan { Computer = "SAMPLE-ONLY", Type = "SAMPLE • illustrative data only", Technician = "Example", Rows = [new("Storage", "Example unavailable reading", "N/A", "SAMPLE • no real device", "UNKNOWN"), new("Windows", "Example service warning", "Stopped", "SAMPLE • no real device", "WARNING", "Running", "Example dependency", "Check service logs")] };
        File.WriteAllText("../docs/SAMPLE.html", Report.Html(example));
        var results = new List<string>();
        void Assert(bool ok, string name) { results.Add((ok ? "PASS " : "FAIL ") + name); }
        const string bx="""{"model_name":"CT1000BX500SSD1","user_capacity":{"bytes":1000000000000},"temperature":{"current":34},"power_on_time":{"hours":24000},"ata_smart_attributes":{"table":[{"id":202,"value":0,"thresh":1,"raw":{"value":100}},{"id":173,"value":0,"raw":{"value":4660}},{"id":5,"raw":{"value":0}},{"id":198,"raw":{"value":0}}]}}""";
        DiskEvidence ReadDisk(string json,string path="test"){
            using var page=JsonDocument.Parse(json);
            return DiskPolicy.Parse(path,page.RootElement);
        }
        var failed=ReadDisk(bx);
        var replay=new Scan{Computer="SYNTHETIC-DISK",Disks=[failed],Rows=[
            new("Storage","OS disk health • 0","Healthy","Get-PhysicalDisk"),
            new("Storage","Drive 0","Wear=0","StorageReliabilityCounter"),
            new("Storage","RAID member status","Intel C600 iaStorAV","Windows storage inventory","UNKNOWN"),
            new("Storage","Reported performance / writes","100% / 20.08 TB","User-provided Sentinel observation")]};
        DiskPolicy.Finish(replay);
        var p1=Diagnosis.Review(replay).First();
        Assert(failed.Remaining==0&&failed.HealthPercent==0&&failed.Used==100&&failed.Status=="Critical"&&failed.Replace,"BX500 202 zero normalized and raw 0x64");
        Assert(failed.Attributes.Values.Any(x=>x.Contains("4660"))&&failed.Attributes["temperature.current"]=="34"&&failed.Attributes["power_on_time.hours"]=="24000","ATA 173 and device evidence");
        Assert(replay.Code==2&&replay.OverallScore==0&&Scoring.State(replay,Scoring.All)=="CRITICAL"&&Diagnosis.Priority(p1)==1&&Diagnosis.Replacement(p1).StartsWith("Replacement required")&&Diagnosis.Next(p1)==DiskPolicy.Immediate,"Critical and P1 override RAID unknown and Windows OK");
        Assert(Report.Html(replay).Contains("Physical Disk Health"),"Graphical disk evidence");
        var unknown=new Scan{Rows=[new("Storage","Virtual volume","DeviceId=0 | SerialNumber=N/A | BusType=RAID","Get-PhysicalDisk"),new("Storage","Drive 0","Wear=0","StorageReliabilityCounter")]};
        DiskPolicy.Finish(unknown);
        Assert(unknown.Disks.Single().Status=="Unknown"&&unknown.Disks[0].Remaining==null&&unknown.HardwareScore==null&&!Diagnosis.Summary(unknown).Contains("does not justify"),"RAID SMART inaccessible");
        Assert(ReadDisk(bx.Replace("CT1000BX500SSD1","Other")).Remaining==null,"No generic 202 interpretation");
        Assert(ReadDisk("""{"rotation_rate":7200,"smart_status":{"passed":true},"ata_smart_attributes":{"table":[{"id":5,"raw":{"value":0}}]}}""").Status=="Healthy","HDD verified SMART");
        Assert(ReadDisk("""{"smart_status":{"passed":true},"nvme_smart_health_information_log":{"critical_warning":0,"percentage_used":4}}""").Status=="Healthy","NVMe verified SMART");
        Assert(ReadDisk("""{"nvme_smart_health_information_log":{"critical_warning":1,"percentage_used":2}}""").Status=="Critical","NVMe override");
        Assert(ReadDisk("""{"nvme_smart_health_information_log":{"critical_warning":0,"percentage_used":109}}""").Replace,"NVMe beyond rated endurance");
        Assert(new[]{0,1,10,11,20,21,50,51,100}.Select(x=>DiskPolicy.Band(x)).SequenceEqual(new[]{"Critical","Critical","Critical","Warning","Warning","Monitor","Monitor","Healthy","Healthy"}),"Policy boundaries");
        var good=ReadDisk(bx.Replace("\"model_name\"","\"smart_status\":{\"passed\":true},\"model_name\"").Replace("\"value\":0,\"thresh\"","\"value\":92,\"thresh\"").Replace("\"value\":100","\"value\":8"),"other");
        Assert(good.Remaining==92&&good.Status=="Healthy","BX500 healthy normalized indicator");
        var multi=new Scan{Disks=[good,ReadDisk(bx)]};
        DiskPolicy.Finish(multi);
        Assert(multi.Disks.Count==2&&multi.Code==2,"Multiple independent disks");
        var payload=new{version="1.1.1",scan=replay,at=replay.Started.ToUniversalTime(),machine=new{},nics=Array.Empty<string>(),assessment=Analysis.Assess(replay),conclusion=Diagnosis.Summary(replay),coverage=Scoring.Ratio(replay),
          decisions=Diagnosis.Review(replay).Select(r=>new{r.Component,r.Issue,r.Source,r.Value,r.Expected,r.Cause,r.Confidence,r.Severity,priority=Diagnosis.Priority(r),action=Diagnosis.Next(r),replacement=Diagnosis.Replacement(r),upgrade=Diagnosis.Upgrade(r),verify=Procedure.For(r).Verify})};
        Assert(s.Code == 4, "Incomplete"); var offline=Report.Html(s);
        Assert(offline.Contains("&lt;script&gt;")&&offline.Split("<script>").Length==2,"HTML escaping with one built-in script");
        Assert(!offline.Contains("src=")&&offline.Contains("default-src 'none'")&&offline.Contains("data-severity"),"Offline HTML and filter metadata");
        var adapter=new Scan{Rows=[new("GPU","NVIDIA devices","header\n0, Card, UUID, driver, 4096 MiB, 573 MiB, 0 %, 47, 2 W","Fixture")]};
        var gpuHtml=Report.Html(adapter);
        Assert(gpuHtml.Contains("573 MiB")&&gpuHtml.Contains("47 &#176;C")&&gpuHtml.Contains("0 %"),"Snapshot values aligned with NVIDIA fields");
        var summary=Formats.Data(s,"executive");
        using(var pdf=PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(summary),PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
        Assert(pdf.PageCount==1&&Math.Abs(pdf.Pages[0].Height.Point-842)<1,"Executive one-page A4 PDF");
        var many=new Scan{Rows=[new("Storage","Win32_DiskDrive","Index=0 | Model=A\nIndex=1 | Model=B","Fixture")]};
        Assert(Report.Html(many).Contains("Disk 1   /   B".Replace("   "," ")),"Multiple disk pagination");
        Assert(Encoding.UTF8.GetString(Formats.Data(s, "csv")).Contains("'=1"), "CSV protection");
        Assert(Encoding.ASCII.GetString(Formats.Data(s, "pdf")).Contains("%%EOF"), "PDF trailer");
        Assert(JsonSerializer.Deserialize<Scan>(Formats.Data(s, "json")).Id == s.Id, "JSON round trip");
        s.Rows.Add(new("Storage", "Test", "12", "Fixture", "CRITICAL")); Assert(s.Code == 2, "Critical overrides incomplete");
        try { History.Query(s); Assert(History.Query().Single().Id == s.Id, "SQLite round trip"); } catch (Exception e) { Assert(false, e.GetType().Name); }
        var p = new Plan(true, false, false, 1, 25, 75, 64, null);
        Assert(Stress.Valid(p) && !Stress.Valid(p with { Limit = 98 }) && !Stress.Valid(p with { Minutes = 0 }) && !Stress.Valid(p with { Disk = true, Drive = "bad" }), "Stress input limits (no execution)");
        try { new Shell().TestPages(); Assert(true, "WPF construction and layout of 16 sections"); } catch (Exception e) { Assert(false, e.ToString()); }
        var window = new Scan();
        for (int i = 0; i < 8; i++) window.Samples.Add(new Sample(DateTime.Now.AddSeconds(i * 5), new() { ["CPU %"] = i == 0 ? 100 : 20, ["RAM %"] = 95 }));
        Rules.Apply(window, 95, 90);
        Assert(window.Rows[0].Severity == "PASS" && window.Rows[1].Severity == "WARNING", "Ignore isolated spike and detect sustained pressure");
        File.WriteAllBytes("../docs/SAMPLE.pdf",Formats.Data(example,"pdf"));
        Assert(Analysis.Assess(new()).StartsWith("Insufficient"),"Empty assessment");
        Assert(Analysis.Assess(example).StartsWith("Requires maintenance"),"Maintenance assessment");
        Assert(Analysis.Assess(new Scan{Rows=[new("GPU","Disabled • card","22","PnP")]}).StartsWith("Requires monitoring"),"Disabled adapter avoids fault classification");
        Assert(Analysis.Assess(new Scan{Rows=[new("Storage","disk","Failure predicted","SMART","CRITICAL")]}).StartsWith("Requires hardware replacement"),"SMART replacement evidence");
        var nv=new Scan();
        using var fixture=JsonDocument.Parse("""{"serial_number":"D1","nvme_smart_health_information_log":{"critical_warning":4,"media_errors":12,"percentage_used":101},"ata_smart_attributes":{"table":[{"name":"UDMA_CRC_Error_Count","raw":{"value":8}}]}}""");
        Health.Smart(nv,"disk",fixture.RootElement);
        DiskPolicy.Finish(nv);
        Assert(nv.Count("CRITICAL")==2&&nv.Count("WARNING")==2&&nv.Disks.Single().Used==101&&nv.Disks.Single().Replace,"NVMe flags, media, critical wear and ATA link evidence");
        Assert(Health.Raid("Status = Failed")=="Unknown"&&Health.Raid("0/0 Optl\n32:1 4 Offln")=="Failed","CLI failure versus member failure");
        Assert(Health.Raid("0/0 Dgrd\n32:1 4 Rbld")=="Rebuilding","RAID rebuilding evidence");
        var cards=Thermal.Parse("<r><gpu><uuid>GPU-A</uuid><temperature><gpu_temp>64 C</gpu_temp><gpu_temp_slow_threshold>70 C</gpu_temp_slow_threshold></temperature></gpu></r>");
        Assert(Thermal.Safe(cards,1,80)&&!Thermal.Safe(cards,2,80)&&!Thermal.Safe([cards[0] with{Temperature=65}],1,80),"Hardware thermal margin and missing sensor");
        Assert(!Thermal.Safe([cards[0],cards[0]],2,80)&&Thermal.Safe([cards[0],cards[0] with{Uuid="GPU-B"}],2,80),"Distinct dual GPU identities");
        Assert(Safety.Memory(1024,8UL<<30,2UL<<30)&&!Safety.Memory(1025,32UL<<30,32UL<<30)&&!Safety.Memory(64,1UL<<30,4UL<<30)&&!Safety.Memory(64,8UL<<30,1UL<<30),"RAM reserve and allocation bounds");
        Assert(!Safety.Space(10L<<30,40L<<30,64L<<20)&&Safety.Space(11L<<30,40L<<30,64L<<20)&&!Safety.Space(14L<<30,100L<<30,0),"Disk reserve including temporary allocation");
        var tmp=Path.Combine(path,"empty.tmp");bool denied=false;
        using(var empty=Safety.Temporary(tmp)){try{using var duplicate=Safety.Temporary(tmp);}catch(IOException){denied=true;}}
        Assert(denied&&!File.Exists(tmp),"Zero-byte file collision and delete on close");
        using(var parent=new CancellationTokenSource())
        using(var group=CancellationTokenSource.CreateLinkedTokenSource(parent.Token)){
            int calls=0;
            Safety.Watch(group,_=>{calls++;parent.Cancel();return Task.CompletedTask;},()=>{},1).GetAwaiter().GetResult();
            Assert(calls==1&&group.IsCancellationRequested,"Emergency stop propagates to linked watcher");
        }
        using(var group=new CancellationTokenSource()){
            bool stopped=false,released=false;
            using var listener=group.Token.Register(()=>released=true);
            try{Safety.Watch(group,_=>throw new IOException("simulated overheat"),()=>{},1).GetAwaiter().GetResult();}catch(IOException){stopped=true;}
            Assert(stopped&&released,"Simulated thermal failure signals worker cancellation");
        }
        using(var group=new CancellationTokenSource()){
            group.Cancel();int calls=0;Safety.Watch(group,_=>Task.CompletedTask,()=>calls++).GetAwaiter().GetResult();
            Assert(calls==0,"Pre-cancel prevents activity");
        }
        var first=new Scan{Bench=new("cpu","protocol",new(){["rate"]=100})};
        var second=new Scan{Bench=new("cpu","protocol",new(){["rate"]=120})};
        Assert(Comparison.Compare(first,second).Contains("+20"),"Benchmark rate comparison");
        second.Bench=second.Bench with{Profile="other"};
        Assert(Comparison.Compare(first,second).Contains("No ranking"),"Reject different hardware");
        first.Samples.Add(new(DateTime.Now,new(){["Disk latency ms"]=5}));
        second.Samples.Add(new(DateTime.Now,new(){["Disk latency ms"]=9}));
        Assert(Comparison.Trends(first,second).Any(t=>t.Contains("possible slowdown")),"Latency change with p95");
        var healthy=new Scan();
        foreach(var c in new[]{"CPU","RAM","Storage","Windows","GPU","Network","Events"})healthy.Rows.Add(new(c,"Observed","0","Fixture","PASS"));
        healthy.Rows.Add(new("CPU","CPU package / core °C","55","Fixture"));
        Assert(Scoring.Component(healthy,"CPU")==null,"Temperature alone does not verify thermal safety");
        healthy.Rows.Add(new("CPU","CPU thermal headroom °C","45","Fixture","PASS"));
        healthy.Rows.Add(new("Storage","Prediction","No failure predicted","SMART","PASS"));
        Assert(Analysis.Assess(healthy).StartsWith("Healthy"),"Healthy only with observed categories");
        Assert(healthy.HardwareScore==100,"Complete hardware evidence permits full score");
        var partial=new Scan{Rows=healthy.Rows.Take(7).ToList()};
        Assert(partial.HardwareScore==null&&Scoring.Component(partial,"CPU")==null&&Scoring.Component(partial,"Storage")==null,"Utilization and OS passes alone insufficient");
        foreach(var gap in new[]{"UNKNOWN","NOT TESTED","NOT SUPPORTED"}){
            var missing=new Scan{Rows=[..healthy.Rows,new("Hardware","Sensor","N/A","Fixture",gap)]};
            Assert(missing.HardwareScore==null&&missing.HardwareState=="Partial"&&missing.OverallScore==null,"Withhold numeric scores for "+gap);
        }
        partial.Rows.Add(new("Storage","SMART","N/A","SMART","UNKNOWN"));
        partial.Rows.Add(Prediction.Interpret(0,0,516,1));
        Assert(partial.HardwareCoverage=="5/6"&&partial.HardwareState=="CRITICAL"&&partial.Code==2,"Incomplete coverage preserves critical prediction");
        Assert(Prediction.Interpret(1,5,0,0).Severity=="UNKNOWN"&&Prediction.Interpret(1,0,1,0).Severity=="UNKNOWN"&&Prediction.Interpret(1,0,516,0).Severity=="INFORMATION","No implicit member pass on Windows prediction");
        Assert(Health.SmartState("""{"passed":false,"other":true}""")=="CRITICAL"&&Health.SmartState("{}")=="UNKNOWN"&&Health.SmartState("""{"passed":true}""")=="PASS","Strict SMART boolean");
        var devices=Vendor.Devices("/dev/sda -d sat # SATA\n/dev/sda -d sat\n/dev/sdb -d ata --set=on\n/dev/csmi0,1 -d ata\n/dev/sda -d megaraid,2").ToArray();
        Assert(devices.Length==3&&devices[0].Args.SequenceEqual(new[]{"-a","-j","-d","sat","/dev/sda"}),"Restricted SMART transport and arguments");
        Assert(Vendor.RaidVisibility(new Scan{Rows=[new("Storage","Win32_SCSIController","Intel SATA RAID","Fixture")]}).Severity=="UNKNOWN"&&Vendor.RaidVisibility(new Scan()).Severity=="INFORMATION","Separate RAID indications from member state");
        Assert(Health.Raid("logicaldrive 1 (RAID 1, OK)")=="Optimal (logical only)"&&Health.Raid("logicaldrive 1 (OK)\n physicaldrive 1:1 (Failed)")=="Failed","HPE member overrides logical status");
        var capacity=new Scan{Type="Recording"};
        for(int i=0;i<=60;i++)capacity.Samples.Add(new(DateTime.Today.AddSeconds(i*5),new(){["RAM %"]=99,["RAM available MiB"]=100}));
        Rules.Apply(capacity,95,90);
        Assert(!Analysis.Assess(capacity).StartsWith("Requires hardware upgrade"),"No upgrade without representative paging");
        capacity.Representative=true;
        foreach(var point in capacity.Samples)point.Values["Pages input/s"]=80;
        Assert(Analysis.Assess(capacity).StartsWith("Requires hardware upgrade"),"Sustained capacity candidate");
        Assert(!Analysis.Assess(window).StartsWith("Requires hardware upgrade"),"Short run avoids upgrade recommendation");
        var drive=new Scan{Rows=[new("Storage","C:","Size=500000000000 | FreeSpace=51250000000","Win32_LogicalDisk")]};
        var reviewed=drive.Reviewed();
        Assert(reviewed.Code==1&&reviewed.Rows.Last().Value.Contains(89.75m.ToString("F2"))&&reviewed.Rows.Last().Action.Contains(48.75m.ToString("F2")),"Fixture calculates decimal GB deficit and occupied percent");
        Assert(drive.Rows.Count==1&&reviewed.Reviewed().Rows.Count==2,"Historical inputs preserved and no duplicate capacity warning");
        drive.FreeTarget=10;
        Assert(drive.Reviewed().Rows.Count==1,"Configurable reserve");
        drive.Rows[0]=drive.Rows[0] with{Value="Size=100 | FreeSpace=20"};drive.FreeTarget=20;
        Assert(drive.Reviewed().Rows.Count==1,"Exactly at reserve");
        drive.Rows[0]=drive.Rows[0] with{Value="Size=0 | FreeSpace=N/A"};
        Assert(drive.Reviewed().Rows.Count==1,"Missing capacity data");
        Assert(Diagnosis.Replacement(new("Events","WHEA","count 1","System","CRITICAL")).StartsWith("No replacement"),"Single event cannot justify replacement");
        Assert(Diagnosis.Replacement(new("Storage","disk","Failure predicted","SMART","CRITICAL")).Contains("recommended"),"Manufacturer failure recommendation");
        Assert(Diagnosis.Replacement(new("GPU","Disabled • PCI","22","PnP"))=="Insufficient evidence","Disabled is not failed");
        Assert(Diagnosis.Summary(new Scan()).Contains("Insufficient"),"Empty assessment cautious");
        Assert(Diagnosis.Summary(healthy).Contains("Healthy"),"Assessed clean fixture");
        Assert(Diagnosis.Ram(capacity),"Representative sustained paging");
        capacity.Samples[5].Values["Disk %"]=100;
        Assert(!capacity.Reviewed().Rows.Any(r=>r.Issue=="Sustained I/O contention"),"Brief disk spike ignored");
        foreach(var point in capacity.Samples){point.Values["Disk %"]=99;point.Values["Disk latency ms"]=50;point.Values["Disk queue"]=4;point.Values["GPU-X VRAM %"]=97;point.Values["LAN link %"]=98;}
        Assert(capacity.Reviewed().Rows.Count(r=>r.Source=="Workload")>=4,"Sustained I/O, RAM, VRAM and network evidence");
        var integrity=new Scan{Rows=[new("Windows","VerifyOnly","Windows Resource Protection found integrity violations.","Integrity • review command output")]};
        Assert(integrity.Reviewed().Code==1&&Procedure.For(integrity.Rows[0]).Command=="sfc /verifyonly","Corruption and verification-only guidance");
        Assert(offline.Contains("Executive machine assessment")&&offline.Contains("Final IT engineer conclusion")&&offline.Contains("Corrective action plan"),"Management report structure");
        var incident=new Finding("Events","Application Error • ID 1000 • test.exe • module driver.dll • exception c0000005","Level 2 • count 3 • first date","Application • 7 days","WARNING");
        Assert(Diagnosis.Lead(incident).Contains("3 occurrences")&&Diagnosis.Priority(incident)==2&&Diagnosis.Summary(new Scan{Rows=[incident]}).Contains("driver.dll"),"Repeated crash identity and frequency");
        Assert(Diagnosis.Priority(incident with{Value="count 1"})==4,"Single historical warning monitored");
        Assert(Diagnosis.Replacement(new("Storage","NVMe critical warning","12","smartctl","CRITICAL",Cause:"Media read-only, Reliability degraded")).StartsWith("Replacement required"),"Combined NVMe service requirement");
        Assert(Diagnosis.Priority(new("Storage","Free space","N/A","Test","UNKNOWN"))==3&&Diagnosis.Priority(new("CPU","Load","20","Test","PASS"))==5,"Gap and pass priority");
        var data=Engine.PS(Engine.Script("Common")+"\n$part='Windows';$src='Fixture';row 'Device' 0 PASS 0;ConvertTo-Json -InputObject @($rows) -Compress",default).GetAwaiter().GetResult();
        Assert(JsonSerializer.Deserialize<Finding[]>(data).Single().Expected=="0","PowerShell numeric threshold survives typed JSON");
        File.WriteAllLines(Path.Combine(Environment.CurrentDirectory, "results.txt"), results); return results.Any(x => x.StartsWith("FAIL")) ? 3 : 0;
    }
}















