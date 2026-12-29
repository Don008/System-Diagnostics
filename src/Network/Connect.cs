using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
public partial class Shell
{
    string host = "", port = "";
    async void Connect()
    {
        if (active != null) return;
        string target = host.Trim();
        if (Uri.CheckHostName(target) == UriHostNameType.Unknown || !int.TryParse(port, out var number) || number is < 1 or > 65535) { MessageBox.Show("Enter one host and TCP port 1–65535."); return; }
        active = new(); active.CancelAfter(20000); var token = active.Token;
        try
        {
            var address = (await Dns.GetHostAddressesAsync(target, token)).First();
            var times = new List<long>(); using var ping = new Ping();
            for (int i = 0; i < 4; i++) { var r = await ping.SendPingAsync(address, TimeSpan.FromSeconds(2), cancellationToken: token); if (r.Status == IPStatus.Success) times.Add(r.RoundtripTime); }
            using var socket = new TcpClient(address.AddressFamily); string tcp = "Connected";
            try { await socket.ConnectAsync(address, number, token); } catch (SocketException e) { tcp = e.SocketErrorCode.ToString(); }
            var row = new Finding("Network", "Explicit connectivity • " + target, $"{address} • loss {(4 - times.Count) * 25}% • mean {(times.Count == 0 ? "N/A" : times.Average().ToString("F1") + " ms")} • TCP {number} {tcp}", "DNS / ICMP / TCP");
            scan.Rows.Add(row); MessageBox.Show(row.Value);
        }
        catch (Exception e) { Engine.Log(e); status.Text = "Connectivity check stopped or unavailable"; }
        finally { active.Dispose(); active = null; }
    }
}
