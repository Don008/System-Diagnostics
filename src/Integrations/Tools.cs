using System.Text.RegularExpressions;
static class Vendor
{
    internal static IEnumerable<(string Value,string[] Args)> Devices(string output)
    {
        var seen=new HashSet<string>();
        foreach(var line in output.Split('\n')){
            var m=Regex.Match(line.Split('#')[0],@"^\s*(/dev/(?:sd[a-z]+|nvme\d+|pd\d+|csmi\d+,\d+))(?:\s+-d\s+(ata|sat|scsi|nvme|megaraid,\d{1,3}|aacraid,\d+,\d+,\d+))?\s*$");
            if(!m.Success)continue;
            var path=m.Groups[1].Value;
            var type=m.Groups[2].Value;
            var key=path+(type.Contains(',')?"@"+type:"");
            if(seen.Add(key))yield return (key,type==""?["-a","-j",path]:["-a","-j","-d",type,path]);
        }
    }
    internal static Finding RaidVisibility(Scan s)
    {
        var hints=s.Rows.Where(r=>r.Issue=="Win32_SCSIController"||r.Source=="Get-PhysicalDisk")
            .SelectMany(r=>r.Value.Split('\n')).Where(l=>Regex.IsMatch(l,@"(?i)RAID|PERC\b|Smart Array|iaStor")).ToArray();
        if(hints.Length==0)return new("Storage","RAID discovery","No controller or bus indication found. Array presence unverified","Windows storage inventory");
        var evidence=string.Join(" / ",hints);
        return new("Storage","RAID member status",evidence,"Windows storage inventory","UNKNOWN","Member-level evidence",
            "Controller or bus indication alone cannot establish array presence or member health",
            Regex.IsMatch(evidence,"(?i)Intel|iaStor")?"Verify RAID configuration and member status in Intel RST or the OEM console":"Inspect physical members in the controller management console");
    }
    static string Locate(string relative)
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var p = relative.StartsWith("@") ? Path.Combine(Environment.SystemDirectory, relative[1..]) : Path.Combine(root, relative);
        if (!File.Exists(p)) return null;
        for (FileSystemInfo f = new FileInfo(p); f != null; f = f is FileInfo file ? file.Directory : ((DirectoryInfo)f).Parent)
            if (f.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        return p;
    }
    public static string Nvidia() => Locate("@nvidia-smi.exe") ?? Locate(@"NVIDIA Corporation\NVSMI\nvidia-smi.exe");
    public static async Task Collect(Scan s, CancellationToken token)
    {
        var nv = Nvidia();
        if(nv!=null)try{Thermal.Record(s,await Thermal.Read(token));}
        catch(Exception e){token.ThrowIfCancellationRequested();Engine.Log(e);s.Rows.Add(new("GPU","NVIDIA thermal limits","N/A","NVIDIA-SMI XML","UNKNOWN"));}
        if (nv != null) try
            {
                var text = await Engine.Run(nv, ["--query-gpu=index,name,uuid,driver_version,memory.total,memory.used,utilization.gpu,temperature.gpu,power.draw,fan.speed,pcie.link.gen.current,pcie.link.width.current,clocks.gr", "--format=csv"], token, 12);
                s.Rows.Add(new("GPU", "NVIDIA devices", text.Trim(), "NVIDIA-SMI"));
            }
            catch (Exception e) { token.ThrowIfCancellationRequested(); Engine.Log(e); s.Rows.Add(new("GPU", "NVIDIA telemetry", "N/A", "NVIDIA-SMI", "UNKNOWN")); }
        else s.Rows.Add(new("GPU", "NVIDIA telemetry", "N/A", "NVIDIA-SMI", "NOT SUPPORTED"));
        bool found = false;
        foreach (string path in new[] { @"HPE\Smart Storage Administrator\ssacli\bin\ssacli.exe", @"LSI\StorCLI\storcli64.exe", @"Dell\PERCCLI\perccli64.exe", @"Dell\SysMgt\perccli\perccli64.exe", @"Broadcom\StorCLI\storcli64.exe", @"MegaRAID\StorCLI\storcli64.exe", @"Smart Storage Administrator\ssacli\bin\ssacli.exe", @"HP\hpssacli\bin\hpssacli.exe" })
        {
            var exe = Locate(path); if (exe == null) continue; found = true;
            try
            {
                var hpe = path.Contains("ssacli");
                var output = await Engine.Run(exe, hpe ? ["ctrl", "all", "show", "config"] : ["/call", "show"], token, 25);
                var lines = output.Split('\n').Where(l => Regex.IsMatch(l, @"(?i)^\s*(physicaldrive|logicaldrive|array |Smart Array|\d+:\d+ |[0-9]+/[0-9]+ |Controller =|Model =|Status =)") && !Regex.IsMatch(l, "(?i)key|token|pass|secret")).Take(300);
                var data = string.Join("\n", lines);
                foreach(var member in lines.Where(l=>Regex.IsMatch(l,@"(?i)^\s*(physicaldrive|\d+:\d+\s)")))
                    s.Rows.Add(new("Storage","RAID physical member",member.Trim(),Path.GetFileName(path)));
                var state = Health.Raid(data);
                s.Rows.Add(new("Storage", "RAID • " + state, data.Length == 0 ? "N/A" : data, Path.GetFileName(path), state switch { "Failed" => "CRITICAL", "Degraded" or "Rebuilding" => "WARNING", "Unknown" or "Optimal (logical only)" => "UNKNOWN", _ => "INFORMATION" }, "Optimal", "Verify individual member states", "Check controller console and backups", "Heuristic"));
            }
            catch (Exception e) { token.ThrowIfCancellationRequested(); Engine.Log(e); s.Rows.Add(new("Storage", "RAID status", "Unknown", Path.GetFileName(path), "UNKNOWN")); }
        }
        if (!found) s.Rows.Add(RaidVisibility(s));
        foreach(var row in s.Rows.Where(r=>r.Source=="AttributedSMART"&&r.Issue.StartsWith("PhysicalDrive")).ToArray()){
            try{using var page=JsonDocument.Parse(row.Value);s.Disks.Add(DiskPolicy.Parse(row.Issue,page.RootElement,"WMI ATA"));}
            catch(JsonException){s.Rows.Add(new("Storage",row.Issue,"Invalid ATA page","WMI","UNKNOWN"));}
        }
        var smart = Locate(@"Diagnostics Central Agent\smartctl.exe") ?? Locate(@"smartmontools\bin\smartctl.exe");
        if (smart == null) { s.Rows.Add(new("Storage", "Extended SMART", "smartctl unavailable in trusted installation directory", "smartctl", "NOT SUPPORTED", "Device SMART attributes", "Optional tool unavailable", "Check approved smartmontools installation and controller support")); return; }
        try
        {
            string devices="";
            try{devices=await Engine.Run(smart, ["--scan"], token, 20);}
            catch(Exception){token.ThrowIfCancellationRequested();s.Rows.Add(new("Storage","Default SMART scan failed","Check device access and installation","smartctl","UNKNOWN"));}
            if(s.Rows.Any(r=>r.Issue=="Win32_SCSIController"&&Regex.IsMatch(r.Value,"(?i)iaStor|Intel.*RAID"))){
                try{devices+="\n"+await Engine.Run(smart,["--scan","-d","csmi"],token,15);}
                catch(Exception){token.ThrowIfCancellationRequested();s.Rows.Add(new("Storage","CSMI enumeration","Intel pass-through unavailable or unsupported","smartctl","UNKNOWN"));}
            }
            var paths=Devices(devices).Take(64).ToArray();
            if(paths.Length==0)s.Rows.Add(new("Storage","No supported SMART paths","N/A","smartctl","UNKNOWN"));
            else if(Devices(devices).Skip(64).Any()||devices.Split('\n').Any(l=>l.TrimStart().StartsWith("/dev/")&&!Devices(l).Any()))s.Rows.Add(new("Storage","SMART paths omitted","Unsupported or over limit","smartctl","UNKNOWN"));
            var budget=Stopwatch.StartNew();
            foreach (var item in paths)
            {
                try
                {
                    if(s.Type!="Full"&&budget.Elapsed.TotalSeconds>=60){
                        s.Rows.Add(new("Storage","Quick Scan SMART time budget","Run Full Scan to inspect remaining paths","smartctl","UNKNOWN"));break;
                    }
                    using var json = JsonDocument.Parse(await Engine.Run(smart, item.Args, token, s.Type=="Full"?30:12, true));
                    var root = json.RootElement;
                    Health.Smart(s,item.Value,root);
                    if(!root.TryGetProperty("smart_status",out _))s.Rows.Add(new("Storage",item.Value+" smart_status","N/A","smartctl","UNKNOWN"));
                    foreach (string key in new[] { "model_name", "serial_number", "firmware_version", "temperature", "power_on_time", "power_cycle_count", "smart_status", "nvme_smart_health_information_log", "ata_smart_attributes", "scsi_error_counter_log" })
                    {
                        if (!root.TryGetProperty(key, out var field)) continue;
                        var severity=key=="smart_status"?Health.SmartState(field.ToString()):"INFORMATION";
                        s.Rows.Add(new("Storage", item.Value + " " + key, field.ToString(), "smartctl", severity, "Review device specifications", "Device specific", "Check backup and inspect SMART details"));
                    }
                }
                catch (Exception e) { token.ThrowIfCancellationRequested(); Engine.Log(e); s.Rows.Add(new("Storage", item.Value, e is OperationCanceledException?"Timeout":e is JsonException?"Invalid SMART JSON":"Device open or query failed. Check access and pass-through", "smartctl", "UNKNOWN")); }
            }
        }
        catch (Exception e) { token.ThrowIfCancellationRequested(); Engine.Log(e); s.Rows.Add(new("Storage", "SMART enumeration", "N/A", "smartctl", "UNKNOWN")); }
    }
}



