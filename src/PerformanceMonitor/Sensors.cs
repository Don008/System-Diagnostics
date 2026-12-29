public partial class Shell
{
    DateTime checkedAt;
    bool checking;
    Dictionary<string, double?> lastSensors = new();
    async void Sensors()
    {
        if (checking || (DateTime.Now - checkedAt).TotalSeconds < 5) return; checking = true;
        var d = new Dictionary<string, double?>();
        try
        {
            var data = await Engine.PS(Engine.Script("CpuSensors")+"\n"+@"$reading=Read-CpuTelemetry;if($null -ne $reading.Temperature){'cpuTemperature='+[int]$reading.Temperature};$ErrorActionPreference='SilentlyContinue';$s=Get-CimInstance -Namespace root\LibreHardwareMonitor -ClassName Sensor;foreach($kind in 'gpu'){foreach($t in 'Temperature','Load'){if($kind -eq 'cpu' -and $t -eq 'Load'){continue};$a=$s | Where-Object {$_.Identifier -match $kind -and $_.SensorType -eq $t -and $_.Name -notmatch 'Distance|Margin'};if($a){$kind+$t+'='+[int](($a | Measure-Object Value -Maximum).Maximum)}}}", default);
            foreach (var line in data.Split('\n'))
            {
                var pair = line.Split('='); if (pair.Length == 2 && int.TryParse(pair[1], out int n)) d[pair[0] switch { "cpuTemperature" => "CPU °C", "gpuTemperature" => "GPU °C", _ => "GPU %" }] = n;
            }
            var nv = Vendor.Nvidia(); if (nv != null)
            {
                var rows = (await Engine.Run(nv, ["--query-gpu=utilization.gpu,temperature.gpu,memory.used,memory.total,uuid", "--format=csv,noheader,nounits"], default, 6)).Split('\n').Select(l => l.Split(',')).Where(a => a.Length == 5).ToArray();
                foreach(var row in rows)
                    if(int.TryParse(row[2],out int used)&&int.TryParse(row[3],out int total)&&used>=0&&total>0&&row[4].Trim().StartsWith("GPU-"))
                        d[row[4].Trim()+" VRAM %"]=100.0*used/total;
                int i = 0; foreach (var k in new[] { "GPU %", "GPU °C", "GPU MiB" })
                {
                    var vals = rows.Select(r => int.TryParse(r[i], out int n) ? (double?)n : null).ToArray(); i++; if (vals.Max() != null) d[k] = i == 3 ? vals.Sum() : vals.Max();
                }
            }
        }
        catch (Exception e) { Engine.Log(e); }
        finally { lastSensors = d; checkedAt = DateTime.Now; checking = false; }
    }
}
