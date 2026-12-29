global using System;
global using System.IO;
global using System.Linq;
global using System.Collections.Generic;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Text;
global using System.Text.Json;
global using System.Diagnostics;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
using System.Security.Principal;

public record Finding(string Component, string Issue, string Value, string Source, string Severity = "INFORMATION", string Expected = "N/A", string Cause = "N/A", string Action = "N/A", string Confidence = "Observed")
{
    public DateTime Time { get; init; } = DateTime.Now;
    public string Evidence => Source + " • " + Value;
}
public class Scan
{
    public int FreeTarget {get;set;}=20;
    public bool Representative {get;set;}
    public Scan Reviewed(){
        var copy=(Scan)MemberwiseClone();
        copy.Rows=[..Rows];
        Diagnosis.Evaluate(copy);
        return copy;
    }
    public Benchmark Bench {get;set;}
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Started { get; set; } = DateTime.Now;
    public string Computer { get; set; } = Environment.MachineName;
    public string Type { get; set; } = "Quick";
    public string Technician { get; set; } = "";
    public double Seconds { get; set; }
    public List<Sample> Samples { get; set; } = [];
    public List<DiskEvidence> Disks {get;set;}=[];
    public List<Finding> Rows { get; set; } = [];
    public int Count(string s) => Rows.Count(x => x.Severity == s);
    public double? HardwareScore => Scoring.Mean(this,Scoring.Hardware);
    public string HardwareCoverage => Scoring.Ratio(this,Scoring.Hardware);
    public string HardwareState => Scoring.State(this,Scoring.Hardware);
    public double? OverallScore => Scoring.Mean(this,Scoring.All);
    public int Code => Count("CRITICAL") > 0 ? 2 : Count("WARNING") > 0 ? 1 : Rows.Any(x => x.Severity is "UNKNOWN" or "NOT SUPPORTED" or "NOT TESTED") ? 4 : 0;
    public string Summary => $"{Computer}   •   {Type}   {Started:g}   |   {Count("CRITICAL")} critical    {Count("WARNING")} warnings";
}
static class Engine
{
    public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Diagnostics", "SystemDiagnostics");
    public static bool Admin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    public static void Log(Exception e) { try { Directory.CreateDirectory(Home); File.AppendAllText(Path.Combine(Home, "errors.log"), $"{DateTime.Now:u} {e.GetType().Name} {e.HResult} {e.StackTrace}\n"); } catch { } }
    public static string Script(string name) { using var r = new StreamReader(typeof(Scan).Assembly.GetManifestResourceStream(name + ".ps1")); return r.ReadToEnd(); }
    public static async Task<string> Run(string path, string[] args, CancellationToken token, int seconds = 65, bool smart = false)
    {
        using var p = new Process { StartInfo = new(path) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 } };
        foreach (var a in args) p.StartInfo.ArgumentList.Add(a);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds)); token.ThrowIfCancellationRequested();
        p.StartInfo.WorkingDirectory = Environment.SystemDirectory;
        p.StartInfo.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
        p.Start(); try
        {
            var stdout = p.StandardOutput.ReadToEndAsync(timeout.Token); var stderr = p.StandardError.ReadToEndAsync(timeout.Token);
            await p.WaitForExitAsync(timeout.Token); await stderr;
            if (smart ? (p.ExitCode & 3) != 0 : p.ExitCode != 0) throw new InvalidOperationException("Command failed " + p.ExitCode);
            return await stdout;
        }
        finally { if (!p.HasExited) try { p.Kill(true); p.WaitForExit(3000); } catch (Exception e) { Log(e); } }
    }
    public static Task<string> PS(string body, CancellationToken token) => Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding=[Text.Encoding]::UTF8;$ProgressPreference='SilentlyContinue';" + body))], token);
    public static async Task Collect(Scan s, CancellationToken ct, Action<int, string> progress, int days = 7, string[] checks = null)
    {
        string[] probes = ["Inventory", "Storage", "Windows", "Network", "Reliability", "CpuRead", "Events", "Processes"];
        if (s.Type == "Full") probes = [.. probes, "Extended", "Server", "Daily"];
        int i = 0; foreach (var name in probes)
        {
            progress(100 * i++ / probes.Length, name);
            try
            {
                var data = await PS("$days=" + days + ";\n" + Script("Common") + "\n" + (name=="CpuRead"?Script("CpuSensors")+"\n":"") + Script(name) + "\nConvertTo-Json -InputObject @($rows) -Compress -Depth 4", ct);
                var list = JsonSerializer.Deserialize<Finding[]>(data);
                if (list.Length == 0) throw new InvalidDataException();
                s.Rows.AddRange(list);
            }
            catch (Exception e) { ct.ThrowIfCancellationRequested(); Log(e); s.Rows.Add(new(name switch{"CpuRead"=>"CPU","Reliability"=>"Storage","Inventory" or "Server" or "Extended"=>"Hardware",_=>name}, "Collection unavailable", "N/A", name, "UNKNOWN")); }
        }
        if (s.Type == "Full")
        {
            s.Rows.Add(new("CPU", "Runtime instruction support", $"SSE2 {System.Runtime.Intrinsics.X86.Sse2.IsSupported}, AVX {System.Runtime.Intrinsics.X86.Avx.IsSupported}, AVX2 {System.Runtime.Intrinsics.X86.Avx2.IsSupported}, AVX512F {System.Runtime.Intrinsics.X86.Avx512F.IsSupported}", ".NET"));
            foreach (var test in new[] { "VerifyOnly", "CheckHealth", "ScanHealth" })
            {
                if (!Admin || checks?.Contains(test) != true) { s.Rows.Add(new("Windows", test, "Administrator and selection required", "Integrity", "NOT TESTED")); continue; }
                progress(92, test);
                try
                {
                    bool sf = test == "VerifyOnly";
                    string result = await Run(Path.Combine(Environment.SystemDirectory, sf ? "sfc.exe" : "Dism.exe"), sf ? ["/verifyonly"] : ["/Online", "/Cleanup-Image", "/" + test], ct, 3600);
                    s.Rows.Add(new("Windows", test, result.Replace("\0", "").Trim(), "Integrity • review command output"));
                }
                catch (Exception e) { ct.ThrowIfCancellationRequested(); Log(e); s.Rows.Add(new("Windows", test, "Command failed or timed out", "Integrity", "UNKNOWN")); }
            }
        }
        if(s.Type=="Full")await Prediction.Collect(s,ct);
        progress(97, "Vendor checks"); await Vendor.Collect(s, ct);
        DiskPolicy.Finish(s);
        while ((DateTime.Now - s.Started).TotalSeconds < 42)
        {
            progress(98, "Sampling performance"); await Task.Delay(1000, ct);
        }
        s.Seconds = (DateTime.Now - s.Started).TotalSeconds;
        progress(100, "Complete");
    }
}








public record Benchmark(string Profile,string Protocol,Dictionary<string,double> Metrics);
