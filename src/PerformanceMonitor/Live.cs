using System.Runtime.InteropServices;
public record Sample(DateTime Time, Dictionary<string, double?> Values);
sealed class Meter : IDisposable
{
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(IntPtr src, IntPtr data, out IntPtr q);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr q, string path, IntPtr data, out IntPtr c);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr q);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr c, uint fmt, IntPtr t, out Value v);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr q);
    [StructLayout(LayoutKind.Sequential)] struct Value { public uint Status; public double Number; }
    IntPtr q; Dictionary<string, IntPtr> counters = new();
    public Meter()
    {
        PdhOpenQueryW(0, 0, out q);
        void Add(string k, string p) { if (PdhAddEnglishCounterW(q, p, 0, out var c) == 0) counters[k] = c; }
        Add("Pages input/s", @"\Memory\Pages Input/sec");
        Add("Disk queue", @"\PhysicalDisk(_Total)\Avg. Disk Queue Length");
        Add("CPU %", @"\Processor(_Total)\% Processor Time");
        Add("CPU MHz", @"\Processor Information(_Total)\Processor Frequency");
        Add("RAM available MiB", @"\Memory\Available MBytes");
        Add("Disk idle %", @"\PhysicalDisk(_Total)\% Idle Time");
        Add("Disk latency ms", @"\PhysicalDisk(_Total)\Avg. Disk sec/Transfer");
        Add("Disk MiB/s", @"\PhysicalDisk(_Total)\Disk Bytes/sec");
        PdhCollectQueryData(q);
    }
    public void TrackDrives(Scan scan)
    {
        var rows=scan.Rows.FirstOrDefault(r=>r.Issue=="Win32_PerfFormattedData_PerfDisk_PhysicalDisk");
        if(rows==null)return;
        foreach(var line in rows.Value.Split('\n')){
            var m=System.Text.RegularExpressions.Regex.Match(line,@"^Name=((\d+)(?: [A-Za-z]:)*) \|");
            if(!m.Success)continue;
            var key="Disk "+m.Groups[2].Value+" latency ms";
            if(!counters.ContainsKey(key)&&PdhAddEnglishCounterW(q,@"\PhysicalDisk("+m.Groups[1].Value+@")\Avg. Disk sec/Transfer",0,out var handle)==0)counters[key]=handle;
        }
    }
    readonly Dictionary<string,(long rx,long tx,DateTime at,long speed)> links=new();
    long last,lastRx,lastTx; DateTime when;
    public Sample Read()
    {
        var d = new Dictionary<string, double?>();
        bool good = PdhCollectQueryData(q) == 0;
        foreach (var (k, c) in counters) d[k] = good && PdhGetFormattedCounterValue(c, 0x200, 0, out var v) == 0 && v.Status <= 1 && double.IsFinite(v.Number) ? v.Number : null;
        if (d.Remove("Disk idle %", out var idle)) d["Disk %"] = 100 - idle;
        foreach(var key in d.Keys.Where(k=>k.EndsWith(" latency ms")).ToArray())d[key]*=1000;
        if (d.ContainsKey("Disk MiB/s")) d["Disk MiB/s"] /= 1048576;
        var m = new Memory(); if(GlobalMemoryStatusEx(m)){d["RAM %"]=m.load;d["RAM used MiB"]=(m.total-m.free)/1048576.0;}
        try
        {
            var interfaces=System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(x=>x.OperationalStatus==System.Net.NetworkInformation.OperationalStatus.Up).ToArray();
            var adapters=interfaces.Select(x=>x.GetIPStatistics()).ToArray();
            long rx=adapters.Sum(x=>x.BytesReceived),tx=adapters.Sum(x=>x.BytesSent),bytes=rx+tx;
            var now = DateTime.UtcNow;
            for(int i=0;i<interfaces.Length;i++){
                var nic=interfaces[i];var stats=adapters[i];
                if(nic.NetworkInterfaceType!=System.Net.NetworkInformation.NetworkInterfaceType.Ethernet||nic.Speed<=0)continue;
                if(links.TryGetValue(nic.Id,out var old)&&old.speed==nic.Speed&&now>old.at)
                    d[nic.Name+" link %"]=800.0*Math.Max(stats.BytesReceived-old.rx,stats.BytesSent-old.tx)/nic.Speed/(now-old.at).TotalSeconds;
                links[nic.Id]=(stats.BytesReceived,stats.BytesSent,now,nic.Speed);
            }
            double? Rate(long old,long current)=>when==default||current<old||now<=when?null:(current-old)/(now-when).TotalSeconds/1048576;
            d["Upload MiB/s"]=Rate(lastTx,tx);d["Download MiB/s"]=Rate(lastRx,rx);lastRx=rx;lastTx=tx;
            d["Network MiB/s"] = when == default || last > bytes ? null : (bytes - last) / (now - when).TotalSeconds / 1048576; when = now; last = bytes;
        }
        catch { d["Network MiB/s"] = null; }
        return new(DateTime.Now, d);
    }
    [StructLayout(LayoutKind.Sequential)] public class Memory { public uint length = 64, load; public ulong total, free, page, pageFree, virt, virtFree, ext; }
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx([In, Out] Memory m);
    public void Dispose() => PdhCloseQuery(q);
}
