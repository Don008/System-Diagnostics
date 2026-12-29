static class Comparison
{
    public static IEnumerable<string> Trends(Scan a,Scan b)
    {
        yield return $"{a.Computer} • {a.Started:g} → {b.Computer} • {b.Started:g}\n{a.Type} ({a.Samples.Count} samples) → {b.Type} ({b.Samples.Count} samples). Match workloads before attributing changes.";
        foreach(var k in a.Samples.Concat(b.Samples).SelectMany(x=>x.Values.Keys).Distinct()){
            double[] Values(Scan s)=>s.Samples.Select(x=>x.Values.GetValueOrDefault(k)).OfType<double>().Where(double.IsFinite).Order().ToArray();
            var x=Values(a);var y=Values(b);
            if(x.Length==0||y.Length==0){yield return k+" • unavailable in one period";continue;}
            double mean=x.Average(),next=y.Average(),delta=next-mean;
            double P95(double[] v)=>v[(int)Math.Ceiling(.95*v.Length)-1];
            string change=mean==0?"zero baseline":(100*delta/mean).ToString("+0.0;-0.0;0")+"%";
            var note=k.Contains("latency")&&mean>0&&next>=mean*1.2&&next-mean>=1?" • possible slowdown":k.Contains("°C")&&delta>=5?" • warmer":"";
            yield return $"{k}{note}\nMean {mean:F2} → {next:F2} ({delta:+0.00;-0.00;0}, {change}) • p95 {P95(x):F2} → {P95(y):F2} • peak {x.Last():F2} → {y.Last():F2} • n {x.Length}/{y.Length}";
        }
        foreach(var r in b.Rows.Where(Analysis.Alert)){
            var prior=a.Rows.FirstOrDefault(o=>o.Component==r.Component&&o.Issue==r.Issue);
            if(prior==null||!Analysis.Alert(prior))yield return "Newly observed • "+r.Issue;
            else if(r.Component=="Storage"&&long.TryParse(prior.Value,out long before)&&long.TryParse(r.Value,out long after)&&after>before)
                yield return $"Increased storage counter • {r.Issue} • {before} → {after}. Confirm drive identity.";
        }
        foreach(var r in a.Rows.Where(Analysis.Alert)){
            var match=b.Rows.FirstOrDefault(x=>x.Issue==r.Issue&&x.Component==r.Component);
            if(match?.Severity=="PASS")yield return "Now passing • "+r.Issue;
            else if(match==null)yield return "No longer observed • resolution unconfirmed • "+r.Issue;
        }
    }
    public static string Compare(Scan a,Scan b)
    {
        if(a.Id==b.Id)return "Select two distinct records.";
        var x=a.Bench;var y=b.Bench;
        if(x==null||y==null||string.IsNullOrWhiteSpace(x.Profile)||x.Profile!=y.Profile||x.Protocol!=y.Protocol)return "Different or missing hardware profile or workload. No ranking.";
        var lines=new List<string>{a.Computer+" → "+b.Computer,x.Profile,x.Protocol};
        foreach(var (name,value) in x.Metrics)
            if(y.Metrics.TryGetValue(name,out double v)&&value>0)lines.Add($"{name}    {value:N2} → {v:N2}    {(v/value-1)*100:+0.0;-0.0;0}%");
        return lines.Count>3?string.Join("\n",lines):"No common measured benchmark rates.";
    }
    public static async Task Prepare(Scan s,Plan p,CancellationToken ct)
    {
        var cmd=@"$ErrorActionPreference='Stop';$c=Get-CimInstance Win32_Processor; $mem=(Get-CimInstance Win32_PhysicalMemory|Measure-Object Capacity -Sum).Sum;if(!$c.Name -or !$mem){throw 'Missing profile'};($c | ForEach-Object {$_.Name.Trim()+' / '+$_.NumberOfLogicalProcessors}) -join ', ';[math]::Round($mem/1GB).ToString()+' GiB'";
        if(p.Disk)cmd+=";$disk=Get-Partition -DriveLetter "+p.Drive[0]+" | Get-Disk;if(!$disk.FriendlyName){throw 'Disk identity'};$disk.FriendlyName;$disk.BusType";
        var profile=(await Engine.PS(cmd,ct)).Trim();
        if(p.Compute||p.Vram)profile+="\n"+p.Card.Name.Split('•').Last().Trim();
        s.Bench=new(profile,$"v1 • CPU {p.Cpu}, RAM {(p.Ram?p.MiB:0)} MiB, compute {p.Compute}, VRAM {p.Vram}, disk {p.Disk}, duty {p.Load}%, {p.Minutes} min",new());
    }
}
public partial class Shell
{
    readonly List<Scan> imported=[];
    void Benchmarks()
    {
        page.Children.Add(Label("Compare completed, user-authorized benchmarks by CPU model, logical count, installed memory and selected devices. No workload starts here. Positive change means a higher rate."));
        var records=new List<Scan>(imported);
        try{records.AddRange(History.Query().Where(x=>x.Bench!=null));}catch(Exception e){Engine.Log(e);page.Children.Add(Label("History unavailable. Use local JSON."));}
        page.Children.Add(Btn("Load local benchmark JSON",()=>{
            var picker=new Microsoft.Win32.OpenFileDialog{Filter="Diagnostics JSON|*.json",Multiselect=true};
            if(picker.ShowDialog(this)!=true)return;
            try{
                foreach(var file in picker.FileNames){
                    if(new FileInfo(file).Length>16*1024*1024)throw new InvalidDataException();
                    var item=JsonSerializer.Deserialize<Scan>(File.ReadAllBytes(file));
                    if(item?.Type!="Stress"||item.Bench?.Metrics is not {Count:>0 and <=32}||item.Rows==null||item.Rows.Any(r=>r==null)||string.IsNullOrWhiteSpace(item.Bench.Protocol)||item.Bench.Metrics.Values.Any(x=>!double.IsFinite(x)||x<0))throw new InvalidDataException();
                    if(!records.Concat(imported).Any(x=>x.Id==item.Id))imported.Add(item);
                }
                ShowPage(view);
            }catch(Exception e){Engine.Log(e);MessageBox.Show("Choose a completed 1.1 benchmark JSON file up to 16 MiB.");}
        }));
        if(records.Count<2){page.Children.Add(Label($"{records.Count} eligible records. Load two matching benchmark results to compare."));return;}
        ComboBox Pick(int i){var c=new ComboBox{ItemsSource=records.ToArray(),SelectedIndex=i,DisplayMemberPath="Summary",Margin=new(6)};page.Children.Add(c);return c;}
        var a=Pick(0);var b=Pick(1);var result=Label("");
        page.Children.Add(Btn("Compare first → second",()=>result.Text=Comparison.Compare((Scan)a.SelectedItem,(Scan)b.SelectedItem)));
        page.Children.Add(result);
    }
}
