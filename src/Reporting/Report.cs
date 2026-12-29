static class Report
{
    public static string Default = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Diagnostics", "SystemDiagnostics", "Reports");
    public const string Title = "SYSTEM DIAGNOSTICS • IT Infrastructure Department • System Health and Diagnostic Report";
    public static string Html(Scan s)=>Encoding.UTF8.GetString(Dashboard.Build(s,"html"));
    public static string Save(Scan s, string folder, string format,IEnumerable<Scan> previous=null)
    {
        Directory.CreateDirectory(folder);
        var safe = System.Text.RegularExpressions.Regex.Replace(s.Computer, "[^a-zA-Z0-9_.-]", "_");
        var extension=format is "technical" or "executive"?"pdf":format;
        var path = Path.Combine(folder, $"DIAGNOSTICS_{safe}_{s.Started:yyyy-MM-dd_HHmmss}_{format}.{extension}");
        if (File.Exists(path)) path = Path.ChangeExtension(path, Guid.NewGuid().ToString("N") + "." + extension);
        if(previous==null&&format is "pdf" or "html")try{previous=History.Query();}catch(Exception e){Engine.Log(e);}
        var bytes=Formats.Data(s,format,previous);
        using var f = new FileStream(path, FileMode.CreateNew);
        f.Write(bytes); return path;
    }
}
