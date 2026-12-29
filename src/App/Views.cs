public partial class Shell
{
    Meter meter = new();
    List<Sample> live = [];
    System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    WrapPanel charts = new();
    bool recording,representative;
    int freeTarget=20;
    async void Tick(object sender, EventArgs args)
    {
        timer.Stop(); try
        {
            if (view is "Dashboard" or "Performance Monitor" || recording || active != null)
            {
                var sample = await Task.Run(()=>{lock(meter)return meter.Read();});
                if (view == "Performance Monitor" || active != null || view == "Dashboard" || recording) Sensors();
                if ((DateTime.Now - checkedAt).TotalSeconds <= 12) foreach (var pair in lastSensors) sample.Values[pair.Key] = pair.Value;
                live.Add(sample); if (live.Count > 3600) live.RemoveAt(0);
                if (view is "Dashboard" or "Performance Monitor") Draw();
            }
        }
        catch (Exception e) { Engine.Log(e); }
        finally { timer.Start(); }
    }
    void Draw()
    {
        charts.Children.Clear();
        foreach (var key in new[] { "CPU %", "RAM %", "Disk %", "Network MiB/s", "CPU MHz", "Disk latency ms", "Disk MiB/s", "CPU °C", "GPU %", "GPU °C", "GPU MiB" })
        {
            var data = live.TakeLast(60).Select(s => s.Values.GetValueOrDefault(key)).ToArray();
            var pane = new StackPanel { Width = 188, Margin = new(4), Background = Ink(dark ? "#203451" : "#FFFFFF") };
            pane.Children.Add(Label(key + "    " + (data.LastOrDefault()?.ToString("0.##") ?? "N/A")));
            double max = Math.Max(1, key.EndsWith("%") ? 100 : data.Max() ?? 1);
            var line = new System.Windows.Shapes.Polyline { Height = 44, Stroke = Ink("#139BBA"), StrokeThickness = 2, Margin = new(5) };
            for (int i = 0; i < data.Length; i++) if (data[i] is double d) line.Points.Add(new Point(i * 3, 42 - 40 * Math.Clamp(d / max, 0, 1)));
            pane.Children.Add(line); charts.Children.Add(pane);
        }
    }
    void MonitorPage()
    {
        var cb = new ComboBox { ItemsSource = new[] { 1, 5, 10, 30 }, SelectedItem = (int)timer.Interval.TotalSeconds };
        cb.SelectionChanged += (_, _) => timer.Interval = TimeSpan.FromSeconds((int)cb.SelectedItem);
        page.Children.Add(Label("Refresh interval (seconds)")); page.Children.Add(cb);
        page.Children.Add(Label("Top consumers from latest scan"));
        foreach (var r in scan.Rows.Where(x => x.Issue.StartsWith("Top "))) page.Children.Add(new Expander { Header = r.Issue, Content = Label(r.Value), Foreground = Foreground });
        var normal=new CheckBox{Content="Recording captures a representative production workload",IsChecked=representative,Foreground=Foreground};
        normal.Click+=(_,_)=>representative=normal.IsChecked==true;
        page.Children.Add(normal);
        page.Children.Add(Btn(recording ? "Stop and save recording" : "Record performance", () =>
        {
            if (recording) { try { scan = new Scan { Started = live.FirstOrDefault()?.Time ?? DateTime.Now, Type = "Recording", Representative=representative, Samples = [.. live], Technician = tech }; scan.Seconds=(DateTime.Now-scan.Started).TotalSeconds;Rules.Apply(scan,cpuLimit,ramLimit);Summarize(scan); History.Query(scan); } catch (Exception e) { Engine.Log(e); status.Text = "History unavailable"; } }
            else live.Clear(); if(recording)representative=false; recording = !recording; ShowPage(view);
        }));
    }
    static void Summarize(Scan s)
    {
        foreach (var k in s.Samples.SelectMany(x => x.Values.Keys).Distinct())
        {
            var a = s.Samples.Select(x => x.Values.GetValueOrDefault(k)).OfType<double>().ToArray();
            if (a.Length > 0) s.Rows.Add(new("Performance", k, $"Mean {a.Average():F2} • Peak {a.Max():F2} • n={a.Length}", "Live counters"));
        }
    }
    void Past()
    {
        try
        {
            var scans = History.Query();
            ComboBox Picker(int i)
            {
                var c = new ComboBox { ItemsSource = scans.ToArray(), DisplayMemberPath = "Summary", SelectedIndex = scans.Count > i ? i : -1, Margin = new(6) }; page.Children.Add(c); return c;
            }
            var a = Picker(0); var b = Picker(1);
            page.Children.Add(Btn("Open first scan", () => { if (a.SelectedItem is Scan s) { scan = s.Reviewed(); ShowPage("Dashboard"); } else status.Text="Select a saved result first"; }));
            var diff = new StackPanel();
            page.Children.Add(Btn("Compare second → first", () =>
            {
                diff.Children.Clear(); if (a.SelectedItem is Scan x && b.SelectedItem is Scan y)
                {
                    foreach (var d in Comparison.Trends(y,x).Concat(History.Compare(y, x))) diff.Children.Add(Label(d));
                    if (diff.Children.Count == 0) diff.Children.Add(Label("No row differences"));
                }
                else diff.Children.Add(Label("Select two scans"));
            }));
            page.Children.Add(diff);
        }
        catch (Exception e) { Engine.Log(e); page.Children.Add(Label("SQLite history unavailable")); }
    }
}
