sealed partial class Dashboard
{
    void Media(){
        foreach(var d in s.Disks){
            string Pct(int? x)=>x.HasValue?x+"%":"N/A";
            string color=d.Status switch{"Healthy"=>Green,"Critical"=>Red,"Monitor" or "Warning"=>Amber,_=>Gray};
            var points=history.Append(s).Select(x=>(x.Started,Disk:x.Disks.FirstOrDefault(z=>d.Serial!=null&&z.Serial==d.Serial&&d.Model==z.Model)))
                .Where(x=>x.Disk?.Remaining!=null).TakeLast(8).ToList();
            var facts=d.Attributes.Select(k=>k.Key+"    "+k.Value).SelectMany(t=>Wrap(t,664,12)).DefaultIfEmpty("No attribute table returned").ToArray();
            int n=0;
            foreach(var chunk in facts.Chunk(17)){
                Page("Physical Disk Health","08   STORAGE   /   "+(++n));
                Card(36,155,722,200);
                T(55,174,d.Identity,16,Navy,true,540);End(735,174,d.Status,16,color,true);
                T(55,207,$"{d.Source}    /    {d.Path}    /    {d.Confidence}    /    Firmware {d.Firmware??NA}",12,Sub,false,670);
                T(55,239,$"Health {Pct(d.HealthPercent)}     Remaining {Pct(d.Remaining)}     Lifetime used {Pct(d.Used)}     Replacement {(d.Replace?"required":"review evidence")}     P{d.Priority}",14,color,true,676);
                var y=269;
                foreach(var line in Wrap(d.Reason+" • "+d.Action,668,13).Take(4)){T(55,y,line,13,Text);y+=18;}
                Card(36,370,722,229,"Remaining endurance   /   measured history");
                if(points.Count<2)T(55,457,"Insufficient comparable readings for a trend.",14,Gray);
                else for(int j=0;j<points.Count;j++){
                    var p=points[j];int x=64+j*84;
                    int height=p.Disk.Remaining.Value;
                    Box(x,535-height,36,Math.Max(1,height),Blue,2);
                    T(x,511-height,height+"%",11,Text,true);
                    T(x,547,p.Started.ToString("yy-MM-dd"),11,Sub);
                    T(x,563,p.Started.ToString("HH:mm"),11,Sub);
                }
                Card(36,614,722,438,"SMART attributes and device counters");
                y=671;
                foreach(var line in chunk){T(55,y,line,12,Text,false,670);y+=21;}
            }
        }
    }
    void Storage(){
        Media();
        var disks=Row("Win32_DiskDrive").Split('\n',StringSplitOptions.RemoveEmptyEntries);
        foreach(var d in disks.DefaultIfEmpty(NA)){
            Page("Storage health","08   STORAGE");
            var index=Field(d,"Index");var serial=Field(d,"SerialNumber");
            var physical=s.Rows.FirstOrDefault(r=>r.Component=="Storage"&&serial!=NA&&Field(r.Value,"SerialNumber")==serial&&r.Value.StartsWith("DeviceId="));
            var id=Field(physical?.Value,"DeviceId");
            var counters=Row("Drive "+id);
            string diskState=Row("OS disk health • "+id);
            double? SmartNumber(string key,string property){
                if(serial==NA)return null;
                foreach(var row in s.Rows.Where(r=>r.Source=="smartctl"&&r.Issue.EndsWith(" "+key))){
                    if(!s.Rows.Any(o=>o.Source=="smartctl"&&o.Issue==row.Issue.Split(' ')[0]+" serial_number"&&o.Value.Trim()==serial))continue;
                    try{using var json=JsonDocument.Parse(row.Value);if(json.RootElement.TryGetProperty(property,out var v)&&v.TryGetDouble(out var n))return n;}catch(JsonException){}catch(InvalidOperationException){}
                }
                return null;
            }
            var smartPaths=s.Rows.Where(r=>r.Source=="smartctl"&&r.Issue.EndsWith(" serial_number")&&r.Value.Trim()==serial&&serial!=NA).Select(r=>r.Issue.Split(' ')[0]).ToArray();
            bool Match(Finding r)=>r.Source=="smartctl"&&(serial!=NA&&r.Issue.StartsWith(serial+" • ")||smartPaths.Any(p=>r.Issue.StartsWith(p+" ")));
            var smart=s.Rows.FirstOrDefault(r=>Match(r)&&r.Issue.EndsWith(" smart_status"));
            string prediction=smart==null?NA:Health.SmartState(smart.Value) switch{"PASS"=>"Passed","CRITICAL"=>"Critical",_=>NA};
            var raid=s.Rows.OrderByDescending(r=>r.Severity=="CRITICAL"?3:Analysis.Alert(r)?2:r.Issue=="RAID • Unknown"?1:0).FirstOrDefault(r=>r.Issue.StartsWith("RAID •"))?.Issue.Split('•').Last().Trim()??"Unknown";
            var perf=Row("Win32_PerfFormattedData_PerfDisk_PhysicalDisk").Split('\n').FirstOrDefault(o=>Field(o,"Name").Split(' ')[0]==index);
            string letter=Field(perf,"Name").Split(' ').Skip(1).FirstOrDefault(t=>t.EndsWith(':'));
            string volume=Row(letter);
            double? capacity=Number(Field(d,"Size"))/1073741824;
            double? size=Number(Field(volume,"Size"))/1073741824,free=Number(Field(volume,"FreeSpace"))/1073741824;
            double? used=size>0&&free<=size?1-free/size:null;
            Card(36,155,722,196);T(54,168,$"Disk {index}   /   {Field(d,"Model")}",16,Navy,true,495);
            End(738,171,Field(physical?.Value,"MediaType")+"   •   "+Field(physical?.Value,"BusType"),13,Blue,true,150);
            T(54,203,$"Serial   {serial}      •      Firmware   {Field(d,"FirmwareRevision")}      •      Capacity   {Num(capacity)} GiB",14,Text,false,670);
            T(54,237,letter==null?"Volume mapping unavailable":$"Mapped volume  {letter}    /    {Num(size-free)} GiB used of {Num(size)} GiB",14,Sub);
            End(736,234,Num(used*100)+(used!=null?"%":""),18,Navy,true);
            Bar(54,267,682,used,used>.9?Amber:Blue,13);
            Box(54,302,24,24,Navy,5);Mid(66,306,index,11,White,true,20);
            T(89,305,"Location   "+Field(physical?.Value,"PhysicalLocation"),13,Text,false,645);
            Card(36,368,352,225,"Device status");
            var metrics=new[]{("Windows health",diskState),("Prediction (OS)",Row($"Disk {index} • Windows failure prediction")),("SMART",prediction),("Power-on hours",Num(Number(Field(counters,"PowerOnHours"))??SmartNumber("power_on_time","hours")??SmartNumber("nvme_smart_health_information_log","power_on_hours"))),("Host RAID",raid)};
            int y=417;foreach(var (label,value) in metrics){
                T(54,y,label,14,Sub);End(369,y,value,14,value switch{"Healthy" or "Passed"=>Green,"Failure predicted" or "Critical" or "Failed" or "Unhealthy"=>Red,"Degraded" or "Rebuilding" or "Warning"=>Amber,_=>Gray},true,175);
                y+=33;
            }
            Card(402,368,356,225,"Wear and thermals");
            var evidence=s.Disks.FirstOrDefault(x=>serial!=NA&&x.Serial==serial);
            double? wear=evidence?.Used,temp=SmartNumber("temperature","current")??Number(Field(counters,"Temperature"));
            if(temp==0)temp=null;
            Gauge(494,480,49,"Endurance used",wear,wear==null?"Unknown":"Reported",wear==null?Gray:Blue,"%");
            Gauge(665,480,49,"Temperature",temp,temp==null?"Unknown":"Measured",temp==null?Gray:Teal,"°C",Math.Max(temp??0,100));
            Mid(580,562,"Wear is a counter, not a lifetime forecast.",12,Sub);
            var rates=new[]{Number(Field(perf,"DiskReadBytesPersec"))/1048576,Number(Field(perf,"DiskWriteBytesPersec"))/1048576};
            Card(36,611,352,220,"Read and write speed");
            T(54,652,"Disk snapshot   /   MiB per second",13,Sub);
            for(int i=0;i<2;i++){
                int top=692+i*58;
                T(54,top,i==0?"Read":"Write",13,Text,true);End(365,top,Num(rates[i])+" MiB/s",13,Text,true);
                Bar(54,top+24,311,rates[i]/Math.Max(.01,rates.Max()??0),i==0?Blue:Teal);
            }
            var key="Disk "+index+" latency ms";
            bool per=s.Samples.Any(a=>a.Values.ContainsKey(key));
            Plot(402,611,356,220,per?"Disk latency":"All disks  /  latency","ms",Times,"No disk latency samples.",Read(per?key:"Disk latency ms",per?"Disk "+index:"System",Purple));
            var flags=s.Rows.Where(r=>(Match(r)||r.Source==DiskPolicy.Source&&evidence!=null&&r.Issue.StartsWith(evidence.Identity))&&Analysis.Alert(r)).ToList();
            Card(36,850,722,206,"SMART exceptions");
            T(54,896,"ATTRIBUTE",11,Sub,true);T(419,896,"OBSERVED",11,Sub,true);T(584,896,"SEVERITY",11,Sub,true);
            Line(54,918,738,918);
            if(flags.Count==0){
                T(54,937,evidence==null||evidence.Status=="Unknown"?"Unknown   /   Manual SMART verification required":"No abnormal attributes detected in available readings.",15,Gray,true);
                T(54,972,"A healthy logical device does not establish the condition of RAID members.",13,Sub,false,673);
                T(54,1002,"Confirm member status, spare capacity and media counters in the controller utility.",13,Sub,false,672);
            }else{
                y=932;foreach(var f in flags.Take(3)){
                    T(54,y,f.Issue,13,Text,false,350);T(419,y,f.Value,13,Text,true,150);T(584,y,f.Severity,13,Color(f.Severity),true);y+=29;
                }
                if(flags.Count>3)T(54,1020,"All exceptions appear in issue analysis.",12,Sub);
            }
        }
    }
}





