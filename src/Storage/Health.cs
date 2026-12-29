using System.Text.RegularExpressions;
static class Health
{
    public static string SmartState(string raw)
    {
        try{
            using var json=JsonDocument.Parse(raw);
            if(json.RootElement.ValueKind==JsonValueKind.Object&&json.RootElement.TryGetProperty("passed",out var ok))
                return ok.ValueKind switch{JsonValueKind.True=>"PASS",JsonValueKind.False=>"CRITICAL",_=>"UNKNOWN"};
        }catch(JsonException){}
        return "UNKNOWN";
    }
    public static string Raid(string text)
    {
        var lines=text.Split('\n').Where(x=>Regex.IsMatch(x,@"(?i)^\s*(physicaldrive|logicaldrive|array\s|\d+:\d+\s|\d+/\d+\s)")).ToArray();
        bool Has(string expression)=>lines.Any(x=>Regex.IsMatch(x,@"(?i)\b("+expression+@")\b"));
        return Has("failed|offln|offline|flt|ugbad|ubad|fail")?"Failed":Has("rbld|rebuilding|recovering")?"Rebuilding":
            Has("dgrd|degraded|pdgd|missing|partially degraded|msng|partiallydegraded")?"Degraded":lines.Any(l=>Regex.IsMatch(l,@"(?i)^\s*(?:logicaldrive.*\bOK\b|\d+/\d+\s.*\b(?:Optl|Optimal)\b|\d+/\d+\s+Optl\b)"))?"Optimal (logical only)":"Unknown";
    }
    public static void Smart(Scan s,string device,JsonElement root)
    {
        s.Disks.Add(DiskPolicy.Parse(device,root));
        static long? Num(JsonElement obj,string key)=>obj.TryGetProperty(key,out var n)&&n.ValueKind==JsonValueKind.Number&&n.TryGetInt64(out var value)?value:null;
        string id=root.TryGetProperty("serial_number",out var serial)&&!string.IsNullOrWhiteSpace(serial.ToString())?serial.ToString():device;
        void Flag(string label,long? value,string cause,string action,string severity="WARNING",string expected="0"){
            if(value>0)s.Rows.Add(new("Storage",id+" • "+label,value.ToString(),"smartctl",severity,expected,cause,action,"Device counter"));
        }
        const string verify="Verify backups, repeat the reading and inspect the drive and controller logs";
        if(root.TryGetProperty("smartctl",out var ctl)&&Num(ctl,"exit_status") is long code){
            if((code&4)!=0)s.Rows.Add(new("Storage",id+" • incomplete SMART response","N/A","smartctl","UNKNOWN"));
            if((code&8)!=0&&!root.TryGetProperty("smart_status",out _))Flag("SMART failure bit",code,"Device reports failing health",verify,"CRITICAL");
        }
        if(root.TryGetProperty("nvme_smart_health_information_log",out var nv)){
            long flags=Num(nv,"critical_warning")??-1;
            string[] reasons=["Spare below threshold","Temperature outside limit","Reliability degraded","Media read-only","Volatile backup failure","Persistent memory issue"];
            if(flags>0)Flag("NVMe critical warning",flags,string.Join(", ",reasons.Where((_,i)=>(flags&(1L<<i))!=0).Append($"mask 0x{flags:X}")),verify,"CRITICAL");
            if(flags<0)s.Rows.Add(new("Storage",id+" • NVMe critical flags","N/A","smartctl","UNKNOWN"));
            Flag("Media errors",Num(nv,"media_errors"),"Historical media or integrity errors",verify);
            if(Num(nv,"available_spare") is long spare&&Num(nv,"available_spare_threshold") is long limit&&spare<limit&&flags is >=0&&(flags&1)==0)
                s.Rows.Add(new("Storage",id+" • NVMe spare",spare+"%","smartctl","CRITICAL",">= "+limit+"%","Spare reserve depleted",verify));
            // DiskPolicy evaluates rated endurance across the supported transports.
        }
        if(root.TryGetProperty("ata_smart_attributes",out var attrs)&&attrs.TryGetProperty("table",out var rows))
            foreach(var a in rows.EnumerateArray()){
                if(!a.TryGetProperty("raw",out var raw)||!a.TryGetProperty("name",out var name))continue;
                var label=name.ToString();
                if(!Regex.IsMatch(label,"Reallocat|Pending_Sector|Offline_Uncorrectable|UDMA_CRC|Reported_Uncorrect",RegexOptions.IgnoreCase))continue;
                Flag(label,Num(raw,"value"),label.Contains("CRC")?"Possible link or cable issue":"Historical media counter. Confirm vendor semantics",verify);
            }
        if(root.TryGetProperty("temperature",out var t)&&Num(t,"current") is long temp&&Num(t,"drive_trip") is long trip&&trip is >25 and <=120&&temp>=trip-5)
            Flag("Drive temperature °C",temp,"Near the device-reported trip point","Inspect cooling and airflow",temp>=trip?"CRITICAL":"WARNING","Below "+(trip-5)+" °C");
    }
}



