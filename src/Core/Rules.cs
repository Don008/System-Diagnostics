static class Rules
{
    public static void Apply(Scan s, int cpu, int ram)
    {
        Diagnosis.Evaluate(s);
        foreach (var (part, key, limit) in new[] { ("CPU", "CPU %", cpu), ("RAM", "RAM %", ram) })
        {
            var samples = s.Samples.Where(x => x.Values.GetValueOrDefault(key) != null).ToArray();
            if (samples.Length < 4 || (samples.Last().Time - samples.First().Time).TotalSeconds < 30 || samples.Zip(samples.Skip(1), (a, b) => (b.Time - a.Time).TotalSeconds).Any(x => x > 15))
            {
                s.Rows.Add(new(part, "Sustained utilization", "Insufficient samples", "Performance counters", "NOT TESTED")); continue;
            }
            var avg = samples.Average(x => x.Values[key].Value);
            bool high = avg >= limit && samples.Count(x => x.Values[key] >= limit) >= samples.Length * .9;
            s.Rows.Add(new(part, "Sustained utilization", $"Mean {avg:F1}% across {samples.Length} samples", "Performance counters", high ? "WARNING" : "PASS", $"Below {limit}% sustained", high ? "Sustained workload or resource contention" : "N/A", high ? "Review processes and compare baseline during similar workload" : "N/A", "Sample window"));
        }
    }
    public static async Task Auto(Scan s)
    {
        using var meter = new Meter();
        var task = Engine.Collect(s, default, (_, name) => {if(name=="Windows")lock(meter)meter.TrackDrives(s);});
        while (!task.IsCompleted) { await Task.WhenAny(task, Task.Delay(5000)); Sample sample;lock(meter)sample=meter.Read();await GraphicsSamples.Capture(sample);s.Samples.Add(sample); }
        await task; Apply(s, 95, 90);
    }
}
