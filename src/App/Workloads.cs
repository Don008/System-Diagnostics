public partial class Shell
{
    void Workloads()
    {
        page.Children.Add(Label("Maintenance window only • experimental, unvalidated on hardware. Select multiple tests to combine. GPU tests require NVIDIA OpenCL and temperature data from every NVIDIA GPU. CPU and RAM require active LibreHardwareMonitor WMI. Disk requires healthy direct storage, temperature and reliability counters."));
        CheckBox Choice(string text) { var box = new CheckBox { Content = text, Foreground = Foreground, Margin = new(6) }; page.Children.Add(box); return box; }
        var cpu = Choice("CPU verification"); var ram = Choice("RAM patterns"); var disk = Choice("Temporary file benchmark • disk cutoff 55 °C");
        ComboBox Items(string text, IEnumerable<object> items, bool edit = false) { page.Children.Add(Label(text)); var c = new ComboBox { ItemsSource = items, IsEditable = edit, SelectedIndex = 0 }; page.Children.Add(c); return c; }
        var cards=OpenCl.Cards();
        var compute=Choice("GPU compute verification");var vram=Choice("GPU memory patterns • 16 MiB");
        compute.IsEnabled=vram.IsEnabled=cards.Count>0;
        var adapter=Items(cards.Count==0?"OpenCL GPU • not supported":"OpenCL GPU",cards.Select(c=>c.Name));
        var drive = Items("Disk", DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name));
        var minutes = Items("Minutes • 1–120", ["1", "5", "10", "15", "30", "60"], true);
        var load = Items("Worker duty cycle %", ["25", "50", "75", "100"]);
        string temp = "75", memory = "64"; Field("CPU / GPU cutoff °C • 40–85", temp, x => temp = x); Field("Memory MiB • 16–1024", memory, x => memory = x);
        page.Children.Add(Btn("Review and confirm", async () =>
        {
            if (active != null) return;
            int Num(string text) => int.TryParse(text, out int i) ? i : 0;
            var p = new Plan(cpu.IsChecked == true, ram.IsChecked == true, disk.IsChecked == true, Num(minutes.Text), Num(load.Text), Num(temp), Num(memory), drive.SelectedItem as string,cards.ElementAtOrDefault(adapter.SelectedIndex),cards.Count,compute.IsChecked==true,vram.IsChecked==true);
            if (p.Disk && scan.Rows.Any(x => x.Component == "Storage" && x.Severity == "CRITICAL")) { MessageBox.Show("Critical storage finding. Disk workload blocked."); return; }
            if (!Stress.Valid(p)) { MessageBox.Show("Select workloads and check limits."); return; }
            active = new(); var token = active.Token;
            try
            {
                status.Text = "Checking server role and running VMs";
                string host = await Engine.PS(@"$ErrorActionPreference='Stop';(Get-CimInstance Win32_OperatingSystem).Caption;if(Get-Service vmms -ErrorAction SilentlyContinue){'Running VMs: '+@(Get-VM | Where-Object State -eq Running).Count}", token);
                if (MessageBox.Show(this, host + "\nProduction server warning • risk of downtime, heat and disk wear. Use a maintenance window. Confirm authorization and start?\n" + p, "Start stress workload?", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                var s = new Scan { Type = "Stress", Technician = tech }; status.Text = "Checking thermal and hardware safeguards";
                try{await Comparison.Prepare(s,p,token);}catch(Exception e){token.ThrowIfCancellationRequested();Engine.Log(e);s.Rows.Add(new("Performance","Benchmark profile unavailable","N/A","CIM","UNKNOWN"));}
                await Stress.Execute(p, s, token, (v, t) => { bar.Value = v; status.Text = t; });
                s.Seconds = (DateTime.Now - s.Started).TotalSeconds; s.Samples = live.Where(x => x.Time >= s.Started).ToList(); Summarize(s); scan = s; History.Query(s); status.Text = "Completed"; bar.Value = 100; ShowPage("Dashboard");
            }
            catch (Exception e) { Engine.Log(e); status.Text = token.IsCancellationRequested ? "Stopped" : "Aborted • check temperatures, sensors, events, resources and permissions"; }
            finally { active.Dispose(); active = null; }
        }, "#B62441"));
    }
}
