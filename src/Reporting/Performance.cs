using PdfSharp.Drawing;
sealed partial class Dashboard
{
    record Trace(string Label,string Color,double?[] Values);
    Trace Read(string key,string label=null,string color=Blue)=>new(label??key,color,s.Samples.Select(a=>a.Values.GetValueOrDefault(key)).ToArray());
    string[] Times=>s.Samples.Select(a=>a.Time.ToString("HH:mm:ss")).ToArray();
    static string Stats(double?[] series){
        var a=series.OfType<double>().Where(double.IsFinite).ToArray();
        if(a.Length==0)return "N/A";
        return $"Min {F(a.Min())}    Avg {F(a.Average())}    Max {F(a.Max())}";
    }
    void Plot(int x,int y,int w,int h,string title,string unit,string[] times,string missing,params Trace[] traces){
        Card(x,y,w,h,title);
        End(x+w-16,y+15,unit,12,Sub,true,65);
        var valid=traces.SelectMany(t=>t.Values).OfType<double>().Where(double.IsFinite).ToArray();
        int footer=y+h-14-19*traces.Length;
        if(valid.Length==0){
            Box(x+16,y+47,w-32,h-65,Tint,9);
            Mid(x+w/2,y+h/2-12,"N/A   /   Insufficient data",15,Gray,true);
            int top=y+h/2+16;foreach(var line in Wrap(missing,w-58,12)){Mid(x+w/2,top,line,12,Sub);top+=16;}
            return;
        }
        double min=Math.Min(0,valid.Min()),high=valid.Max();
        if(high>20&&valid.Min()>high*.6)min=Math.Floor(valid.Min()*.95);
        double max=high>0?high*1.08:1;
        if(unit=="%"&&max>100&&high<=100)max=100;
        int left=x+58,right=x+w-22,topY=y+55,bottom=footer-29;
        for(int i=0;i<=2;i++){
            int gy=topY+(bottom-topY)*i/2;
            Line(left,gy,right,gy);End(left-7,gy-8,F(max-(max-min)*i/2),11,Sub,false,43);
        }
        if(times.Length>0){
            T(left,bottom+5,times[0],11,Sub);
            if(times.Length>2)Mid((left+right)/2,bottom+5,times[times.Length/2],11,Sub);
            if(times.Length>1)End(right,bottom+5,times[^1],11,Sub);
        }
        int legend=footer;
        foreach(var t in traces){
            XPoint? last=null;
            for(int i=0;i<t.Values.Length;i++){
                if(t.Values[i] is not double v||!double.IsFinite(v)){last=null;continue;}
                double offset=(double)i/Math.Max(1,t.Values.Length-1);
                if(times.Length==s.Samples.Count&&times.Length>1&&times[0]==s.Samples[0].Time.ToString("HH:mm:ss")&&s.Samples[^1].Time>s.Samples[0].Time)offset=(s.Samples[i].Time-s.Samples[0].Time)/(s.Samples[^1].Time-s.Samples[0].Time);
                var pt=new XPoint(left+(right-left)*offset,bottom-(bottom-topY)*(v-min)/(max-min));
                if(last.HasValue)Path([last.Value,pt],t.Color,2.3);
                Dot(pt.X,pt.Y,t.Values.Length>90?1.1:3,t.Color,$"{times[i]}  •  {t.Label}  {F(v)} {unit}");
                last=pt;
            }
            Dot(x+20,legend+7,4,t.Color);T(x+31,legend,t.Label,12,t.Color,true,76);End(x+w-16,legend,Stats(t.Values),12,Sub,false,w-125);
            legend+=19;
        }
    }
    void Performance(){
        Page("Hardware performance","07   TELEMETRY");
        var a=s.Samples;
        var span=a.Count>0?$"{a.First().Time:HH:mm:ss} – {a.Last().Time:HH:mm:ss}    /    {(a.Last().Time-a.First().Time).TotalSeconds:F1} s    /    {a.Count} samples":"N/A";
        T(36,154,"Monitoring window",14,Navy,true);End(758,154,span,14,Sub);
        var times=Times;
        void Chart(int col,int row,string title,string units,string missing,params Trace[] traces)=>Plot(36+col*368,186+row*220,354,205,title,units,times,missing,traces);
        Chart(0,0,"CPU utilization","%","CPU counters unavailable.",Read("CPU %","CPU"));
        Chart(1,0,"Processor frequency","MHz","Frequency counter unavailable.",Read("CPU MHz","Clock",Teal));
        var free=Read("RAM available MiB","Available",Teal);
        var total=Number(Field(Row("Win32_ComputerSystem"),"TotalPhysicalMemory"))/1048576;
        Chart(0,1,"Physical memory","GiB","Memory counters unavailable.",new Trace("Used",Blue,a.Select(o=>(o.Values.GetValueOrDefault("RAM used MiB")??(total-o.Values.GetValueOrDefault("RAM available MiB")))/1024).ToArray()),free with{Values=free.Values.Select(v=>v/1024).ToArray()});
        var both=Read("Network MiB/s","Combined");
        if(a.Any(o=>o.Values.ContainsKey("Upload MiB/s")))Chart(1,1,"Network throughput","MiB/s","Interface traffic unavailable.",Read("Upload MiB/s","Upload"),Read("Download MiB/s","Download",Teal));
        else Chart(1,1,"Network  /  combined only","MiB/s","Directional counters unavailable.",both);
        Chart(0,2,"GPU utilization  /  busiest","%","No time series. "+GpuSnapshot(6),Read("GPU %","GPU",Purple));
        Chart(1,2,"Graphics memory  /  total","MiB","No time series. "+GpuSnapshot(5),Read("GPU MiB","VRAM",Purple));
        Chart(0,3,"Temperature trends","°C","No temperature series. "+GpuSnapshot(7),Read("CPU °C","CPU"),Read("GPU °C","GPU",Purple));
        Chart(1,3,"Disk activity","%","Physical disk counters unavailable.",Read("Disk %","Active",Teal));
        var adapters=Row("NVIDIA devices").Split('\n').Skip(1).Where(t=>t.Trim().Length>0).ToArray();
        if(adapters.Length>1){
            foreach(var group in adapters.Chunk(7)){
                Page("Graphics adapters","07   DEVICE DETAIL");
                int y=164;
                foreach(var row in group){var f=row.Split(',').Select(x=>x.Trim()).ToArray();
                    Card(36,y,722,111,"GPU "+f.First()+"   /   "+f.ElementAtOrDefault(1));
                    T(54,y+45,string.Join("    •    ",f.Skip(2).Take(2)),13,Sub,false,670);
                    T(54,y+72,"Memory used, utilization, temperature and power     "+string.Join("   /   ",f.Skip(5).Take(4)),13,Text,true,674);y+=125;
                }
            }
        }
    }
    string GpuSnapshot(int index){
        var row=Row("NVIDIA devices").Split('\n').Skip(1).FirstOrDefault()?.Split(',');
        return row?.Length>index?"First GPU snapshot only  •  "+row[index].Trim()+(index==7?" °C":""):"No NVIDIA snapshot available.";
    }
}
