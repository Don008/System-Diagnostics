using System.Text.RegularExpressions;

public sealed record DiskEvidence(string Model,string Serial,string Path,string Source)
{
    public string Firmware {get;set;}
    public long? Bytes {get;set;}
    public int? Used {get;set;}
    public int? Remaining=>Used is int u?Math.Max(0,100-u):null;
    // Only the documented normalized BX500 indicator is shown as a health percentage.
    public int? HealthPercent {get;set;}
    public bool Incomplete {get;set;}=true;
    public bool? SmartPassed {get;set;}
    public string Status {get;set;}="Unknown";
    public bool Replace {get;set;}
    public string Reason {get;set;}
    public string Confidence {get;set;}
    public string Action {get;set;}
    public int Priority {get;set;}
    public Dictionary<string,string> Attributes {get;init;}=new();
    public string Identity=>Model+" • "+(Serial??Path);
}

static class DiskPolicy
{
    internal static bool Exhausted(Finding r)=>r.Source==Source&&r.Severity=="CRITICAL"&&r.Issue.EndsWith("Endurance exhausted");
    internal const string Source="Physical disk";
    internal const string Immediate="Immediate backup and SSD replacement. Confirm the physical serial and verify the backup before removal.";
    internal static string Band(int remaining,int critical=10,int warning=20,int monitor=50)
        =>remaining<=critical?"Critical":remaining<=warning?"Warning":remaining<=monitor?"Monitor":"Healthy";
    static readonly int[] limits=Limits();
    static int[] Limits(){
        var parts=(Environment.GetEnvironmentVariable("DIAGNOSTICS_ENDURANCE_LIMITS",EnvironmentVariableTarget.Machine)??"").Split(',');
        if(parts.Length==3&&int.TryParse(parts[0],out int c)&&int.TryParse(parts[1],out int w)&&int.TryParse(parts[2],out int m)&&0<c&&c<w&&w<m&&m<100)return [c,w,m];
        return [10,20,50];
    }
    static JsonElement Get(JsonElement o,string k)=>o.ValueKind==JsonValueKind.Object&&o.TryGetProperty(k,out var v)?v:default;
    static long? Number(JsonElement o,string k)=>Get(o,k) is {ValueKind:JsonValueKind.Number} v&&v.TryGetInt64(out var n)?n:null;
    static string Text(JsonElement o,string k)=>Get(o,k) is {ValueKind:JsonValueKind.String} v?v.GetString()?.Trim():null;
    static string Id(string x)=>string.IsNullOrWhiteSpace(x)||x is "N/A" or "Unknown"||x.All(c=>c=='0')?null:x.Trim();
    static string Field(string s,string k)=>Regex.Match(s??"",@"(?:^|\|\s*)"+k+@"=([^|\r\n]*)").Groups[1].Value.Trim();
    static bool Bx(string name)=>Regex.IsMatch(name,@"(?i)\bCT\d+BX500SSD1\b");
    internal static DiskEvidence Parse(string path,JsonElement root,string provider="smartctl"){
        var d=new DiskEvidence(Text(root,"model_name")??"Unidentified disk",Id(Text(root,"serial_number")),path,provider){
            Firmware=Text(root,"firmware_version"),Bytes=Number(Get(root,"user_capacity"),"bytes"),
            SmartPassed=Get(Get(root,"smart_status"),"passed").ValueKind switch{JsonValueKind.True=>true,JsonValueKind.False=>false,_=>null}};
        var errors=new List<string>();
        var a=d.Attributes;
        foreach(var k in new[]{"power_cycle_count","temperature","power_on_time","scsi_error_counter_log"})
            if(Get(root,k).ValueKind==JsonValueKind.Object){
                foreach(var v in Get(root,k).EnumerateObject())a[k+"."+v.Name]=v.Value.ToString();
            }else if(Number(root,k) is long value)a[k]=value.ToString();
        var code=Number(Get(root,"smartctl"),"exit_status")??0;
        bool critical=d.SmartPassed==false||(code&24)!=0;
        bool partial=(code&7)!=0;
        bool warning=false;
        if(critical)errors.Add("SMART failure or current prefailure threshold");
        if(partial)errors.Add("Incomplete SMART response, exit "+code);
        var nv=Get(root,"nvme_smart_health_information_log");
        bool nvme=nv.ValueKind==JsonValueKind.Object;
        if(nvme){
            foreach(var n in nv.EnumerateObject())a[n.Name]=n.Value.ToString();
            if(Number(nv,"percentage_used") is >=0 and <=255)d.Used=(int)Number(nv,"percentage_used").Value;
            if(Number(nv,"critical_warning")>0||Number(nv,"available_spare")<Number(nv,"available_spare_threshold")){
                critical=true;errors.Add("NVMe critical mask or depleted spare reserve");}
            if(Number(nv,"media_errors")>0){warning=true;errors.Add("NVMe media errors");}
            partial|=Number(nv,"critical_warning")==null;
        }
        var attrs=Get(Get(root,"ata_smart_attributes"),"table");
        bool ata=attrs.ValueKind==JsonValueKind.Array&&attrs.GetArrayLength()>0;
        if(ata)foreach(var item in attrs.EnumerateArray()){
            var id=Number(item,"id");var raw=Number(Get(item,"raw"),"value");
            var v=Number(item,"value");var t=Number(item,"thresh");
            var label=Text(item,"name")??"Vendor attribute";
            a[$"ATA {id} {label}"]=$"raw {raw?.ToString()??"N/A"}  normalized {v?.ToString()??"N/A"}  threshold {t?.ToString()??"N/A"}";
            if(Text(item,"when_failed")=="now"||v!=null&&t>0&&v<=t&&Get(Get(item,"flags"),"prefailure").ValueKind==JsonValueKind.True){
                critical=true;errors.Add("Device threshold reached on ATA "+id);}
            if(raw>0&&Regex.IsMatch(label,"Reallocat|Pending_Sector|Offline_Uncorrectable|UDMA_CRC|Reported_Uncorrect|Program_Fail|Erase_Fail",RegexOptions.IgnoreCase)){
                warning=true;errors.Add("Inspect "+label);}
            if(id==246&&Bx(d.Model)&&label=="Total_LBAs_Written"&&raw>=0&&Number(root,"logical_block_size") is long sector&&sector is 512 or 4096)
                a["Lifetime host writes"]=$"{raw*sector/1e12:F2} TB / {raw*sector/1099511627776d:F2} TiB";
            if(id!=202||!Bx(d.Model))continue;
            if(v is >=0 and <=100){
                d.HealthPercent=(int)v.Value;
                d.Used=100-d.HealthPercent;
                if(raw is >=0 and <=100&&raw!=d.Used){
                    errors.Add("Conflicting ATA 202 counters");partial=true;
                    d.Used=null;d.HealthPercent=null;
                }
                if(t>0&&v<=t){critical=true;errors.Add("BX500 ATA 202 at manufacturer threshold");}
            }
        }
        if(d.Used==null&&(Bx(d.Model)||nvme||Number(root,"rotation_rate")==0)){
            partial=true;errors.Add("No verified endurance indicator");}
        bool readable=ata||nvme||Get(root,"scsi_error_counter_log").ValueKind==JsonValueKind.Object;
        if(!readable)errors.Add("No physical SMART attributes returned");
        bool missing=partial||!readable||d.SmartPassed!=true;
        d.Incomplete=missing;
        if(missing&&d.SmartPassed==null)errors.Add("Overall SMART status unavailable");
        string band=d.Remaining is int left?Band(left,limits[0],limits[1],limits[2]):"Healthy";
        if(d.Remaining!=null)errors.Add($"{d.Remaining}% endurance remaining ({d.Used}% used)");
        d.Replace=d.Remaining==0;
        d.Status=critical||band=="Critical"?"Critical":warning||band=="Warning"?"Warning":missing?"Unknown":band;
        d.Reason=string.Join(". ",errors.DefaultIfEmpty("Available SMART attributes within checked limits"));
        if(d.Status=="Unknown")d.Reason+=". Physical health unconfirmed";
        return d;
    }
    internal static void Finish(Scan scan){
        var inputs=scan.Disks.ToList();
        scan.Disks.Clear();
        var inventory=scan.Rows.Where(r=>r.Source=="Get-PhysicalDisk"&&r.Value.StartsWith("DeviceId=")).ToList();
        foreach(var r in inventory){
            string serial=Id(Field(r.Value,"SerialNumber")),index=Field(r.Value,"DeviceId");
            var counter=scan.Rows.FirstOrDefault(x=>x.Source=="StorageReliabilityCounter"&&x.Issue=="Drive "+index);
            var matches=inputs.Where(x=>serial!=null&&x.Serial==serial).ToList();
            if(matches.Count>0){
                foreach(var x in matches){
                    x.Firmware??=Field(r.Value,"FirmwareVersion");
                    if(long.TryParse(Field(r.Value,"Size"),out long capacity))x.Bytes??=capacity;
                    if(counter!=null)x.Attributes["Windows counters (unverified)"]=counter.Value;
                    if(Field(r.Value,"MediaType")=="SSD"&&x.Remaining==null&&x.Status=="Healthy"){
                        x.Status="Unknown";x.Incomplete=true;x.Reason="No verified endurance for this SSD";
                    }
                }
                continue;
            }
            var d=new DiskEvidence(r.Issue,serial,"Disk "+index,"Windows storage"){
                Bytes=long.TryParse(Field(r.Value,"Size"),out long size)?size:null,Firmware=Field(r.Value,"FirmwareVersion"),
                Reason="SMART inaccessible. Check privileges, smartctl installation and controller member pass-through."};
            if(counter!=null)d.Attributes["Windows counters"]=counter.Value;
            // Zero is a common unsupported-provider sentinel. Never turn it into a clean result.
            if(Field(r.Value,"MediaType")=="SSD"&&Field(r.Value,"BusType")!="RAID"&&
               int.TryParse(Field(counter?.Value,"Wear"),out var used)&&used is >0 and <=100){
                d.Used=used;
                var band=Band(100-used,limits[0],limits[1],limits[2]);
                if(band is "Critical" or "Warning")d.Status=band;
                d.Replace=used==100;d.Reason+=$" Windows reports {used}% wear.";
            }
            inputs.Add(d);
        }
        if(inventory.Count==0){
            var drives=scan.Rows.FirstOrDefault(x=>x.Issue=="Win32_DiskDrive")?.Value??"";
            foreach(var line in drives.Split('\n').Where(x=>x.StartsWith("Index="))){
                var serial=Id(Field(line,"SerialNumber"));
                if(serial!=null&&inputs.Any(x=>x.Serial==serial))continue;
                inputs.Add(new(Field(line,"Model"),serial,"Disk "+Field(line,"Index"),"Windows storage"){
                    Firmware=Field(line,"FirmwareRevision"),Bytes=long.TryParse(Field(line,"Size"),out long n)?n:null,
                    Reason="No matching physical SMART evidence. Verify provider access and controller visibility."});
            }
        }
        if(inputs.Count==0)inputs.Add(new("Unidentified disk",null,"Inventory","Windows storage"){Reason="No readable physical disk data"});
        foreach(var group in inputs.GroupBy(d=>d.Serial==null?"path:"+d.Path:"serial:"+d.Serial)){
            var d=group.OrderByDescending(x=>x.Replace).ThenBy(x=>x.Status switch{"Critical"=>0,"Warning"=>1,"Monitor"=>2,"Healthy"=>3,_=>4}).ThenBy(x=>x.Incomplete).ThenByDescending(x=>x.Source=="smartctl").First();
            foreach(var other in group.Where(x=>x!=d))
                foreach(var kv in other.Attributes)d.Attributes.TryAdd(other.Source+" "+other.Path+" "+kv.Key,kv.Value);
            scan.Disks.Add(d);
            var severity=d.Status switch{"Critical"=>"CRITICAL","Warning" or "Monitor"=>"WARNING","Healthy"=>"PASS",_=>"UNKNOWN"};
            d.Priority=d.Status switch{"Critical"=>1,"Warning"=>2,"Monitor"=>4,"Healthy"=>5,_=>3};
            d.Confidence=d.Status=="Unknown"?"Insufficient":d.Source=="smartctl"&&d.Serial!=null?"Device reported":"Verify identity";
            d.Action=d.Replace?Immediate:d.Status switch{
                "Critical"=>"Back up immediately. Verify device warnings and arrange urgent service.",
                "Unknown"=>"Manual verification required. Inspect controller member SMART with approved OEM tools.",
                "Healthy"=>"Continue periodic SMART monitoring.",
                "Monitor"=>"Trend remaining endurance and plan capacity for replacement.",
                _=>"Verify backup and repeat SMART inspection with the vendor tool."};
            scan.Rows.Add(new("Storage",d.Identity+" • "+(d.Replace?"Endurance exhausted":d.Status=="Monitor"?"Monitor endurance":"Physical disk health"),
                d.Status+" • "+d.Reason,Source,severity,"No critical warnings, verified media and adequate endurance",d.Reason,d.Action,d.Confidence));
            if(d.Status!="Unknown"&&d.Incomplete)scan.Rows.Add(new("Storage",d.Identity+" • SMART incomplete","Missing status or attributes",Source,"UNKNOWN",Action:"Verify missing SMART fields with approved vendor diagnostics."));
        }
    }
}
