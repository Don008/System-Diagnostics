using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

string Get(string key)=>Environment.GetEnvironmentVariable("DIAGNOSTICS_"+key)??throw new InvalidOperationException("Set DIAGNOSTICS_"+key);
var name=Get("GATEWAY_DNS");
var port=int.Parse(Get("GATEWAY_PORT"));
var lan=IPAddress.Parse(Get("GATEWAY_IP"));
var backendPort=int.Parse(Get("BACKEND_PORT"));
if (args is not ["--check"] and not ["--activate", _, _])
    return Fail("Use --check or --activate <thumbprint> <loopback-ca.pem>.");
using var store = new X509Store(StoreName.My, StoreLocation.LocalMachine);
store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
var candidates = store.Certificates.Where(c => c.HasPrivateKey &&
    c.MatchesHostname(name, allowWildcards:false, allowCommonName:false) &&
    c.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(x =>
        x.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>().Any(o => o.Value=="1.3.6.1.5.5.7.3.1")) &&
    c.Verify()).ToArray();
if (candidates.Length==0) return Fail("No trusted exact SAN server certificate with private key. LAN inactive.");
if (args[0]=="--check"){
    foreach(var c in candidates) Console.WriteLine($"{c.Thumbprint} expires {c.NotAfter:u}");
    return 0;
}
using var cert = candidates.SingleOrDefault(c => string.Equals(c.Thumbprint,args[1],StringComparison.OrdinalIgnoreCase));
if(cert is null) return Fail("Selected certificate unavailable.");
try {
    using var key = cert.GetRSAPrivateKey();
    if(key is null) return Fail("RSA private key unavailable. LAN inactive.");
} catch (System.Security.Cryptography.CryptographicException) {
    return Fail("Missing or inaccessible machine private key. LAN inactive.");
}
// The existing API has its own localhost certificate and private lab CA.
using var ca = X509Certificate2.CreateFromPem(File.ReadAllText(args[2]));
using var leaf = X509Certificate2.CreateFromPem(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[2]))!, "server.pem")));
// The private pinned loopback issuer has no CRL. Require the exact leaf in addition to CA, name and time checks.
var policy = new X509ChainPolicy { TrustMode=X509ChainTrustMode.CustomRootTrust,
    RevocationMode=X509RevocationMode.NoCheck, DisableCertificateDownloads=true };
policy.CustomTrustStore.Add(ca);
using var client = new HttpClient(new SocketsHttpHandler {
    UseProxy=false, UseCookies=false, AllowAutoRedirect=false,
    SslOptions=new SslClientAuthenticationOptions { CertificateChainPolicy=policy,
        RemoteCertificateValidationCallback=(_,peer,_,errors)=>errors==SslPolicyErrors.None && peer!=null && peer.GetRawCertData().AsSpan().SequenceEqual(leaf.RawData) },
    ConnectCallback=async (_,ct)=>{
        var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
        try {
            await socket.ConnectAsync(IPAddress.Loopback,backendPort,ct);
            return new NetworkStream(socket,true);
        } catch { socket.Dispose(); throw; }
    }
}) { BaseAddress=new Uri($"https://localhost:{backendPort}/"),Timeout=TimeSpan.FromMinutes(5) };
using(var probe=await client.GetAsync("api/fleet"))
    if(probe.StatusCode!=HttpStatusCode.Unauthorized) return Fail("Local API authentication check failed.");
var builder=WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
builder.WebHost.UseKestrel().ConfigureKestrel(k=>{
    k.AddServerHeader=false;
    k.Limits.MaxRequestBodySize=12*1024*1024;
    k.Listen(lan,port,l=>{
        l.Use(next=>async connection=>{
            using var session=new KerberosSession();
            connection.Items[typeof(KerberosSession)]=session;
            await next(connection);
        });
        l.UseHttps(h=>{
        h.ServerCertificate=cert;
            h.SslProtocols=SslProtocols.Tls12|SslProtocols.Tls13;
        });
    });
});
var app=builder.Build();
app.Run(async context=>{
    var req=context.Request;
    if(!string.Equals(req.Host.Host,name,StringComparison.OrdinalIgnoreCase) ||
       req.Method is not ("GET" or "POST") || req.Path.Value is not string path ||
       path.StartsWith("//") || path.Contains('\\')){
        context.Response.StatusCode=400;
        return;
    }
    if(path=="/api/computer/enroll"){
        await MachineEnrollment.Handle(context,client);
        return;
    }
    if(path.StartsWith("/internal",StringComparison.OrdinalIgnoreCase)){context.Response.StatusCode=404;return;}
    var uri=new Uri(client.BaseAddress!,req.Path.ToUriComponent()+req.QueryString.ToUriComponent());
    if(uri.GetLeftPart(UriPartial.Authority)!=client.BaseAddress!.GetLeftPart(UriPartial.Authority)){
        context.Response.StatusCode=400;
        return;
    }
    using var msg=new HttpRequestMessage(new HttpMethod(req.Method),uri);
    foreach(var key in new[]{"Authorization","X-Diagnostics","Accept"})
        if(req.Headers.TryGetValue(key,out var v)) msg.Headers.TryAddWithoutValidation(key,v.ToArray());
    if(req.Method=="POST"){
        if(req.ContentLength is null){context.Response.StatusCode=411;return;}
        msg.Content=new StreamContent(req.Body);
        msg.Content.Headers.ContentLength=req.ContentLength;
        msg.Content.Headers.TryAddWithoutValidation("Content-Type",req.ContentType);
    }
    using var reply=await client.SendAsync(msg,HttpCompletionOption.ResponseHeadersRead,context.RequestAborted);
    context.Response.StatusCode=(int)reply.StatusCode;
    foreach(var header in reply.Headers.Concat(reply.Content.Headers))
        if(header.Key is not ("Transfer-Encoding" or "Connection" or "Keep-Alive"))
            context.Response.Headers[header.Key]=header.Value.ToArray();
    await reply.Content.CopyToAsync(context.Response.Body,context.RequestAborted);
});
await app.RunAsync();
return 0;

static int Fail(string reason){ Console.Error.WriteLine(reason); return 2; }
