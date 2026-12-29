static class Formats
{
    public static byte[] Data(Scan s, string fmt,IEnumerable<Scan> previous=null) => fmt switch
    {
        "html" or "pdf" or "executive" => Dashboard.Build(s,fmt,previous),
        "json" => JsonSerializer.SerializeToUtf8Bytes(s, new JsonSerializerOptions { WriteIndented = true }),
        "csv" => Encoding.UTF8.GetBytes("\uFEFFComputer,Date,Type,Component,Severity,Issue,Value,Expected,Cause,Action,Source,Confidence,Timestamp\r\n" + string.Join("\r\n", s.Rows.Select(r => string.Join(",", new[] { s.Computer, s.Started.ToString("O"), s.Type, r.Component, r.Severity, r.Issue, r.Value, r.Expected, r.Cause, r.Action, r.Source, r.Confidence, r.Time.ToString("O") }.Select(Cell))))),
        "technical" => Dashboard.Build(s,fmt,previous),
        _ => throw new ArgumentException("Unsupported format")
    };
    static string Cell(string x) => "\"" + ("=+-@".Contains(x.TrimStart().FirstOrDefault()) ? "'" : "") + x.Replace("\"", "\"\"") + "\"";
}
