public partial class Shell : Window
{
    const string Nameplate = "System Diagnostics";
    StackPanel page = new() { Margin = new(26) };
    StackPanel nav = new() { Width = 224, Background = Ink("#102744") };
    TextBlock status = new() { Margin = new(14) };
    ProgressBar bar = new() { Height = 5, Maximum = 100, Foreground = Brushes.DeepSkyBlue };
    Scan scan = new();
    CancellationTokenSource active;
    string folder = Report.Default, tech = "", view = "Dashboard";
    bool dark = false;
    int days = 7, cpuLimit = 95, ramLimit = 90;
    HashSet<string> selected = new();
    static Brush Ink(string s) => (Brush)new BrushConverter().ConvertFromString(s);
    static TextBlock Label(string text, double size = 15) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size, Margin = new(6) };
    static Button Btn(string name, Action click, string color = "#1758A8")
    {
        var b = new Button { Content = name, Padding = new(12, 8, 12, 8), Margin = new(4, 2, 4, 2), Background = Ink(color), Foreground = Brushes.White, BorderThickness = new(0), HorizontalContentAlignment = HorizontalAlignment.Left };
        b.Click += (_, _) => click(); return b;
    }
    public Shell()
    {
        timer.Tick += Tick; timer.Start(); Closed += (_, _) => { timer.Stop(); meter.Dispose(); };
        Title = Nameplate; Width = 1190; Height = 810; MinWidth = 780; MinHeight = 540; FontFamily = new("Segoe UI"); FontSize = 14;
        var root = new DockPanel(); Content = root;
        void Put(UIElement x, Dock d) { DockPanel.SetDock(x, d); root.Children.Add(x); }
        Put(new ScrollViewer { Content = nav, Background = nav.Background, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Dock.Left);
        var logo = Label("  SYSTEM\n  DIAGNOSTICS", 20); logo.Foreground = Brushes.White; logo.Margin = new(10, 23, 0, 28); nav.Children.Add(logo);
        foreach (var n in new[] { "Dashboard", "Diagnosis & Recommendations", "Issue Analysis", "Machine Assessment", "Performance Benchmark", "Quick Scan", "Full Scan", "Stress Test", "Hardware Information", "Storage Health", "Performance Monitor", "Windows Diagnostics", "Event Log Analysis", "Scan History", "Reports", "Settings" }) nav.Children.Add(Btn(n, () => ShowPage(n), "#102744"));
        var footer = new DockPanel(); var stop = Btn("■   Emergency stop / Cancel", () => active?.Cancel(), "#B62441"); DockPanel.SetDock(stop, Dock.Right); footer.Children.Add(stop); footer.Children.Add(status);
        Put(footer, Dock.Bottom); Put(bar, Dock.Bottom);
        root.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Closing += (_, e) => { if (active != null) { active.Cancel(); e.Cancel = true; status.Text = "Stopping • close again after cancellation"; } };
        ShowPage(view);
    }
    void Field(string label, string current, Action<string> update)
    {
        page.Children.Add(Label(label)); var t = new TextBox { Text = current, Padding = new(8), Margin = new(6) }; t.TextChanged += (_, _) => update(t.Text); page.Children.Add(t);
    }
    void ShowPage(string name)
    {
        view = name; page.Children.Clear(); Background = Ink(dark ? "#142239" : "#F2F6FB"); Foreground = Ink(dark ? "#F2F6FB" : "#112B4B");
        page.Children.Add(Label(name, 29)); page.Children.Add(Label(Environment.MachineName + "   /   " + (Engine.Admin ? "Administrator" : "Standard user") + "   /   v1.3.0"));
        if(name=="Diagnosis & Recommendations"){Recommendations();return;}
        if (name == "Stress Test") { Workloads(); return; }
        if(name=="Performance Benchmark"){Benchmarks();return;}
        if(name is "Issue Analysis" or "Machine Assessment"){Review(name);return;}
        if (name == "Scan History") { Past(); return; }
        if (name is "Dashboard" or "Performance Monitor")
        {
            if (name == "Performance Monitor") MonitorPage();
            page.Children.Add(charts); Draw(); if (name == "Performance Monitor") return;
        }
        if (name == "Settings")
        {
            page.Children.Add(Btn("Switch light / dark", () => { dark = !dark; ShowPage(view); })); foreach (var key in new[] { "CPU", "RAM" })
            {
                var c = new ComboBox { ItemsSource = Enumerable.Range(50, 51), SelectedItem = key == "CPU" ? cpuLimit : ramLimit };
                c.SelectionChanged += (_, _) => { if (key == "CPU") cpuLimit = (int)c.SelectedItem; else ramLimit = (int)c.SelectedItem; };
                page.Children.Add(Label(key + " sustained warning %")); page.Children.Add(c);
            }
            var reserve=new ComboBox{ItemsSource=Enumerable.Range(10,31),SelectedItem=freeTarget};
            reserve.SelectionChanged+=(_,_)=>freeTarget=(int)reserve.SelectedItem;
            page.Children.Add(Label("Target free disk space % for new scans"));page.Children.Add(reserve);
            Field("Technician", tech, x => tech = x); Field("Report directory", folder, x => folder = x); Field("Optional connectivity • one host or gateway", host, x => host = x); Field("TCP port", port, x => port = x); page.Children.Add(Btn("Resolve, ping and connect", Connect)); RedfishForm(); return;
        }
        if (name == "Reports") { ReportPage();return; }
        if (name is "Quick Scan" or "Dashboard") page.Children.Add(Btn("Run Quick Scan", () => Start("Quick")));
        if (name == "Full Scan")
        {
            page.Children.Add(Label("Optional intensive checks • administrator required"));
            foreach (var test in new[] { "VerifyOnly", "CheckHealth", "ScanHealth" })
            {
                var c = new CheckBox { Content = test, IsChecked = selected.Contains(test), IsEnabled = Engine.Admin, Foreground = Foreground, Margin = new(8) };
                c.Click += (_, _) => { if (c.IsChecked == true) selected.Add(test); else selected.Remove(test); }; page.Children.Add(c);
            }
            page.Children.Add(Btn("Run Full Scan", () => Start("Full")));
        }
        if (name == "Event Log Analysis")
        {
            var period = new ComboBox { ItemsSource = new[] { 1, 7, 30, 90 }, SelectedItem = days };
            period.SelectionChanged += (_, _) => days = (int)period.SelectedItem;
            page.Children.Add(Label("Lookback in days • applies to next scan")); page.Children.Add(period); page.Children.Add(Btn("Refresh with Quick Scan", () => Start("Quick")));
        }
        if (name == "Performance Monitor") return;
        if (scan.Rows.Count == 0) { page.Children.Add(Label("No scan loaded • Run Quick Scan to collect local evidence.")); return; }
        page.Children.Add(Label(scan.Summary, 18));page.Children.Add(Label(Analysis.Assess(scan),16)); page.Children.Add(Label(Scoring.Describe(scan)));
        foreach (var r in scan.Rows.Where(x => name switch { "Hardware Information" => x.Component is "Hardware" or "CPU" or "GPU" or "RAM", "Storage Health" => x.Component == "Storage", "Event Log Analysis" => x.Component == "Events", "Windows Diagnostics" => x.Component == "Windows", _ => true }).OrderBy(x => x.Severity == "CRITICAL" ? 0 : x.Severity == "WARNING" ? 1 : 2))
        {
            var header = Label($"{r.Severity}    {r.Component}   /   {r.Issue}"); header.Foreground = r.Severity switch { "PASS" => Ink("#109A72"), "WARNING" => Ink("#DA850D"), "CRITICAL" => Ink("#EF4154"), _ => Foreground };
            page.Children.Add(new Expander { Header = header, Foreground = Foreground, Margin = new(3), Background = Ink(dark ? "#203451" : "#FFFFFF"), IsExpanded = name != "Dashboard" || r.Severity is "CRITICAL" or "WARNING" || r.Component == "Hardware" || r.Issue is "OS / build / uptime" or "IP configuration" or "Win32_Processor", Content = Label($"{r.Value}\nExpected {r.Expected} • Possible cause {r.Cause}\nAction {r.Action} • {r.Source} • {r.Time:g} • {r.Confidence}") });
        }
    }
    async void Start(string type,bool readOnly=false)
    {
        if (active != null) return; active = new(); var next = new Scan { Type = type, FreeTarget=freeTarget, Technician = tech };
        try { await Engine.Collect(next, active.Token, (v, t) => { if(t=="Windows")lock(meter)meter.TrackDrives(next);bar.Value = v; status.Text = t + (v > 0 && v < 97 ? $" • ~{(DateTime.Now - next.Started).TotalSeconds * (100 - v) / v:F0}s remaining" : ""); }, days, readOnly?[]:selected.ToArray()); next.Samples = live.Where(x => x.Time >= next.Started).ToList(); Rules.Apply(next, cpuLimit, ramLimit); Summarize(next); scan = next; try { History.Query(scan); } catch (Exception e) { Engine.Log(e); status.Text = "History unavailable"; } ShowPage(view); }
        catch (OperationCanceledException) { status.Text = "Cancelled"; }
        catch (Exception e) { Engine.Log(e); status.Text = "Scan failed"; }
        finally { active.Dispose(); active = null; }
    }
#if DEBUG
    public void TestPages()
    {
        foreach (var item in nav.Children.OfType<Button>())
        {
            var key = (string)item.Content;
            ShowPage(key); Measure(new Size(1160, 780)); Arrange(new Rect(0, 0, 1160, 780)); UpdateLayout();
            if (page.Children.Count < 3) throw new Exception(key);
        }
        Close();
    }
#endif
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0) return new Application().Run(new Shell());
#if DEBUG
            if (args.SequenceEqual(new[] { "--self-test" })) return Tests.Run();
            if(args.Length==3&&args[0]=="--render-saved"){
                try{
                    var saved=JsonSerializer.Deserialize<Scan>(File.ReadAllText(args[1]));
                    Directory.CreateDirectory(args[2]);
                    foreach(var f in new[]{"pdf","html","executive","technical","csv","json"}){
                        var ext=f is "executive" or "technical"?"pdf":f;
                        var data=Task.Run(()=>Formats.Data(saved,f,Array.Empty<Scan>())).GetAwaiter().GetResult();
                        File.WriteAllBytes(Path.Combine(args[2],"Diagnostics-"+f+"."+ext),data);
                    }
                    return 0;
                }catch(Exception ex){Console.Error.WriteLine(ex);File.WriteAllText("obj/render-error.txt",ex.ToString());return 3;}
            }
#endif
            string output = Report.Default, format = "html";
            int modes = 0;
            for (int i = 0; i < args.Length; i++) switch (args[i])
                {
                    case "--quick": case "--full": modes++; break;
                    case "--silent": break;
                    case "--output": output = args[++i]; break;
                    case "--format": format = args[++i].ToLowerInvariant(); break;
                    default: return 3;
                }
            if (modes != 1 || format is not ("html" or "csv" or "json" or "pdf" or "technical" or "executive")) return 3;

            var s = new Scan { Type = args.Contains("--full") ? "Full" : "Quick" }; Rules.Auto(s).GetAwaiter().GetResult(); Summarize(s);
            try { History.Query(s); } catch (Exception e) { Engine.Log(e); s.Rows.Add(new("History", "SQLite unavailable", "N/A", "SQLite", "UNKNOWN")); }
            Report.Save(s, output, format); return s.Rows.Any(x => x.Source == "Win32_Processor") ? s.Code : 3;
        }
        catch (Exception e) { Engine.Log(e); return 3; }
    }
}
