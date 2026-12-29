using System.Net.Http;
using System.Net.Http.Headers;
public partial class Shell
{
    void RedfishForm()
    {
        page.Children.Add(Label("Authorized iDRAC / iLO / Redfish • HTTPS, trusted certificate, read-only account. Credentials used for this request only."));
        string hostName = "", account = "";
        Field("Management host name", hostName, x => hostName = x);
        Field("User", account, x => account = x);
        var pass = new PasswordBox { Padding = new(8), Margin = new(6) };
        page.Children.Add(pass);
        page.Children.Add(Btn("Read chassis health", async () =>
        {
            if (active != null) return;
            if (Uri.CheckHostName(hostName) == UriHostNameType.Unknown || string.IsNullOrEmpty(account) || account.Contains(':') || pass.SecurePassword.Length == 0) { MessageBox.Show("Enter a valid host, user and password."); return; }
            active = new(); active.CancelAfter(45000); var ct = active.Token;
            var session = new Scan { Type = "Redfish", Technician = tech };
            try
            {
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false }) { BaseAddress = new UriBuilder("https", hostName, 443).Uri, MaxResponseContentBufferSize = 2097152 };
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(account + ":" + pass.Password)));
                pass.Clear();
                async Task<JsonElement> Get(string path)
                {
                    using var doc = JsonDocument.Parse(await client.GetByteArrayAsync(path, ct)); return doc.RootElement.Clone();
                }
                string Val(JsonElement item, string key) => item.TryGetProperty(key, out var value) ? value.ToString() : "N/A";
                void Health(JsonElement item, string label)
                {
                    var health = item.TryGetProperty("Status", out var state) ? Val(state, "Health") : "N/A";
                    var value = health + " • " + Val(item, "Name");
                    foreach (string k in new[] { "Reading", "ReadingCelsius", "ReadingUnits", "PowerOutputWatts" }) if (item.TryGetProperty(k, out var reading)) value += " • " + k + " " + reading;
                    session.Rows.Add(new("Hardware", label, value, "Redfish", health switch { "OK" => "PASS", "Warning" => "WARNING", "Critical" => "CRITICAL", _ => "UNKNOWN" }, "OK", "Review BMC status", "Inspect chassis and management logs"));
                }
                var chassis = await Get("/redfish/v1/Chassis");
                foreach (var node in chassis.GetProperty("Members").EnumerateArray().Take(16))
                {
                    string path = Val(node, "@odata.id");
                    if (!System.Text.RegularExpressions.Regex.IsMatch(path, @"^/redfish/v1/Chassis/[a-zA-Z0-9_.-]+$") || path.Contains("..")) continue;
                    Health(await Get(path), "Chassis");
                    foreach (var endpoint in new[] { "Thermal", "Power" })
                    {
                        try
                        {
                            var data = await Get(path + "/" + endpoint);
                            foreach (var kind in new[] { "Fans", "Temperatures", "PowerSupplies", "Redundancy" }) if (data.TryGetProperty(kind, out var group)) foreach (var item in group.EnumerateArray()) Health(item, kind);
                        }
                        catch (HttpRequestException) { session.Rows.Add(new("Hardware", endpoint, "N/A", "Redfish", "UNKNOWN")); }
                    }
                }
                if (session.Rows.Count == 0) throw new InvalidDataException();
                session.Computer = hostName; session.Seconds = (DateTime.Now - session.Started).TotalSeconds; scan = session; History.Query(scan); ShowPage("Dashboard"); status.Text = "Remote chassis • graphs remain local";
            }
            catch (Exception e) { Engine.Log(e); status.Text = "Redfish unavailable • check authorization, certificate and endpoint"; }
            finally { pass.Clear(); active.Dispose(); active = null; }
        }));
    }
}
