record Plan(bool Cpu, bool Ram, bool Disk, int Minutes, int Load, int Limit, int MiB, string Drive, OpenCl.Card Card=null, int Cards=0, bool Compute=false, bool Vram=false);
static class Stress
{
    public static bool Valid(Plan p) => p.Minutes is >= 1 and <= 120 && p.Load is 25 or 50 or 75 or 100 && p.Limit is >= 40 and <= 85 && p.MiB is >= 16 and <= 1024 && (p.Cpu || p.Ram || p.Disk || p.Compute || p.Vram) && (!(p.Compute || p.Vram) || (p.Card!=null && p.Cards>0)) && (!p.Disk || p.Drive != null && System.Text.RegularExpressions.Regex.IsMatch(p.Drive, @"^[A-Z]:\\$"));
    public static async Task Execute(Plan p, Scan s, CancellationToken stop, Action<int, string> report)
    {
        if (!Valid(p)) throw new ArgumentException();
        var cmd = "$cpu=$" + (p.Cpu || p.Ram) + ";$limit=" + p.Limit + ";$drive='" + (p.Disk ? p.Drive[..1] : "") + "';$since=[DateTime]::FromFileTime(" + DateTime.Now.AddMinutes(-2).ToFileTime() + ");\n" + Engine.Script("Guard");
        async Task Guard(CancellationToken token)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(12000);
            var hardware=Engine.PS(cmd,timeout.Token);
            var gpu=p.Compute||p.Vram?OpenCl.Thermal(p.Limit,p.Cards,timeout.Token):Task.CompletedTask;
            try{
                var first=await Task.WhenAny(hardware,gpu).ConfigureAwait(false);
                await first.ConfigureAwait(false);
                await Task.WhenAll(hardware,gpu).ConfigureAwait(false);
            }catch{timeout.Cancel();try{await Task.WhenAll(hardware,gpu).ConfigureAwait(false);}catch{}throw;}
            if(hardware.Result.Trim()!="OK")throw new IOException();
        }
        await Guard(stop);stop.ThrowIfCancellationRequested();
        using var group = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var ct = group.Token;
        var tasks = new List<Task>(); Exception failure = null;
        void Launch(Action work) => tasks.Add(Task.Factory.StartNew(() => { try { if(ct.IsCancellationRequested)return;Thread.CurrentThread.Priority = ThreadPriority.BelowNormal; work(); } catch (Exception e) { Interlocked.CompareExchange(ref failure, e, null); group.Cancel(); } }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));
        var clock = Stopwatch.StartNew(); var duration = TimeSpan.FromMinutes(p.Minutes);
        group.CancelAfter(duration);
        void Loop(Action cycle)
        {
            while (!ct.IsCancellationRequested)
            {
                var time = Stopwatch.StartNew(); do { cycle(); } while (!ct.IsCancellationRequested && time.ElapsedMilliseconds < 25);
                var delay = (int)(time.Elapsed.TotalMilliseconds * (100 - p.Load) / p.Load);
                if (delay > 0) ct.WaitHandle.WaitOne(delay);
            }
        }
        long calculations = 0, verified = 0, gpuVerified=0;
        try
        {
            if (p.Cpu) for (int i = 0; i < Environment.ProcessorCount; i++) Launch(() => Loop(() =>
            {
                long sum = 0; double square = 0;
                for (int j = 1; j <= 4096; j++) { sum += j; double t = Math.Sqrt(j); square += t * t; }
                if (sum != 8390656 || !(Math.Abs(square - 8390656) < 0.001)) throw new ArithmeticException();
                Interlocked.Add(ref calculations, 4096);
            }));
            if (p.Ram) Launch(() =>
            {
                var m = new Meter.Memory(); 
                if (!Meter.GlobalMemoryStatusEx(m) || !Safety.Memory(p.MiB,m.free,m.pageFree)) throw new IOException("Insufficient memory reserve");
                var a = new uint[p.MiB * 262144]; uint pattern = 0xAAAAAAAA; int index = 0;
                Loop(() =>
                {
                    if (!Meter.GlobalMemoryStatusEx(m) || m.free < 1610612736 || m.pageFree < 1073741824) throw new IOException("Memory pressure");
                    int end = Math.Min(index + 65536, a.Length);
                    for (int j = index; j < end; j++) a[j] = pattern ^ (uint)j;
                    for (int j = index; j < end; j++) if (a[j] != (pattern ^ (uint)j)) throw new ArithmeticException("RAM mismatch");
                    verified += (end - index) * 4; index = end; if (index == a.Length) { index = 0; pattern = ~pattern; }
                });
            });
            if(p.Compute||p.Vram)Launch(()=>gpuVerified=OpenCl.Verify(p.Card,p.Compute,p.Vram,Loop,ct));
            if (p.Disk) Launch(() => Disk(p, ct, Loop, s));
            var ui=SynchronizationContext.Current;
            await Safety.Watch(group,Guard,()=>{
                int percent=Math.Clamp((int)(clock.Elapsed/duration*100),0,100);
                string remaining="Running • "+(duration-clock.Elapsed).ToString(@"hh\:mm\:ss");
                if(ui!=null)ui.Post(_=>{if(!ct.IsCancellationRequested)report(percent,remaining);},null);
                else report(percent,remaining);
            });
        }catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { group.Cancel(); await Task.WhenAll(tasks); }
        stop.ThrowIfCancellationRequested(); if (failure != null) throw failure;
        if(s.Bench!=null){
            double seconds=duration.TotalSeconds;
            if(p.Cpu)s.Bench.Metrics["CPU operations/s"]=calculations/seconds;
            if(p.Ram)s.Bench.Metrics["RAM verified MiB/s"]=verified/1048576.0/seconds;
            if(gpuVerified>0)s.Bench.Metrics["GPU verified words/s"]=gpuVerified/seconds;
        }
        if(p.Compute||p.Vram){
            if(gpuVerified==0)throw new IOException("No verified GPU data");
            s.Rows.Add(new("GPU",p.Card.Name+" verified words",gpuVerified.ToString(),"OpenCL • "+(p.Compute?"compute ":"")+(p.Vram?"16 MiB patterns":"")));
        }
        if (p.Cpu) s.Rows.Add(new("CPU", "Verified calculations", calculations.ToString(), "Integer and square root"));
        if (p.Ram) s.Rows.Add(new("RAM", "Verified bytes", verified.ToString(), "Pattern readback"));
    }
    static void Disk(Plan p, CancellationToken ct, Action<Action> loop, Scan s)
    {
        var drive = new DriveInfo(p.Drive);
        void Space() { if (!Safety.Space(drive.AvailableFreeSpace,drive.TotalSize,0)) throw new IOException("Space reserve"); }
        Space();
        if(!Safety.Space(drive.AvailableFreeSpace,drive.TotalSize,64L<<20))throw new IOException("Space reserve");
        ct.ThrowIfCancellationRequested();
        using var file=Safety.Temporary(Path.Combine(p.Drive,"Diagnostics-"+Guid.NewGuid()+".tmp"));
        var buf = new byte[1 << 20]; Random.Shared.NextBytes(buf);
        for (int i = 0; i < 64 && !ct.IsCancellationRequested; i++){Space();file.Write(buf);}
        int k = 0; var stats = Enumerable.Range(0, 4).Select(_ => new List<double>()).ToArray();
        loop(() =>
        {
            Space(); int mode = k++ % 4; int n = mode < 2 ? buf.Length : 4096;
            file.Position = mode < 2 ? ((k - 1) / 4 % 64) * buf.Length : Random.Shared.Next(16384) * 4096;
            var t = Stopwatch.StartNew();
            if (mode % 2 == 0) file.ReadExactly(buf, 0, n); else file.Write(buf, 0, n);
            var list = stats[mode]; if (list.Count < 100000) list.Add(t.Elapsed.TotalMilliseconds);
        });
        for (int i = 0; i < 4; i++)
        {
            var a = stats[i].Order().ToArray(); if (a.Length == 0) continue;
            if(a.Average()<=0)continue;
            double rate = 1000 / a.Average();
            if(s.Bench!=null)s.Bench.Metrics[new[]{"Sequential read","Sequential write","Random read","Random write"}[i]+" MiB/s"]=rate*(i<2?1:1.0/256);
            s.Rows.Add(new("Storage", new[] { "Sequential read", "Sequential write", "Random read", "Random write" }[i], $"{rate * (i < 2 ? 1 : 1.0 / 256):F2} MiB/s • {rate:F1} IOPS • mean {a.Average():F3} ms • p95 {a[(int)(a.Length * .95)]:F3} ms • p99 {a[(int)(a.Length * .99)]:F3} ms", "64 MiB file • cached reads, write-through • active I/O"));
        }
    }
}
