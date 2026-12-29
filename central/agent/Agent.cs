using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Net.NetworkInformation;

record Settings(string Server,Guid Id,string Key,string Ticket,int Hours,string Ca,DateTime Due,bool Scheduled,string Pending=null);
static partial class Agent
{
    const string Version="1.1.0";
    // MSI can inherit the initiating user's LOCALAPPDATA even when it runs as SYSTEM.
    static readonly bool SystemAccount=System.Security.Principal.WindowsIdentity.GetCurrent().IsSystem;
    static readonly string Home=Path.Combine(SystemAccount
        ? Path.Combine(Environment.SystemDirectory,"config","systemprofile","AppData","Local")
        : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.DoNotVerify),
        "Diagnostics","Central");
    static string stage="open profile";
    static void Log(string message){
        try{
            var path=Path.Combine(LogDirectory(),"agent.log");
            if(File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return;
            if(new FileInfo(path) is { Exists:true, Length:>=1048576 })File.Move(path,path+".1",true);
            File.AppendAllText(path,$"{DateTime.UtcNow:O} pid={Environment.ProcessId} version={Version} system={SystemAccount} {message}{Environment.NewLine}");
        }catch{ /* A log failure must not block delivery. */ }
    }
    static int Fail(string reason,int code=3){
        string text=$"exit={code} stage={stage} {reason}";
        Log(text);
        try{Console.Error.WriteLine(text);}catch{}
        return code;
    }
    static string Explain(Exception e)=>e switch{
        HttpRequestException h=>$"HTTP {h.StatusCode} {h.HttpRequestError}. Check TLS, reachability and enrollment status.",
        TaskCanceledException=>"Operation timed out or cancelled.",
        CryptographicException=>"Encryption or key access failed. Verify original Windows identity and profile. Preserve existing files.",
        UnauthorizedAccessException=>"Access denied. Check agent profile permissions.",
        IOException when stage=="lock"=>"Cannot acquire agent lock. Check for another running instance or file permissions.",
        JsonException=>"Invalid JSON in configuration or diagnostic data.",
        InvalidDataException when stage=="scan"=>"CPU inventory unavailable. Check WMI/CIM under the task identity.",
        IOException when e.Message=="Queue full"=>"100 pending reports. Restore synchronization before scanning.",
        _=>"Check the indicated operation and Windows event logs."
    };
    static string Config=>Path.Combine(Home,"agent.dpapi");
    static string[] Queue()=>Directory.GetFiles(Home,"*.queue").Order().ToArray();
    static string Secret()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    static byte[] Read(string path)=>ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
    static void Save(string path,object value){
        var temp=path+".new";
        File.WriteAllBytes(temp,ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(value),null,DataProtectionScope.CurrentUser));
        File.Move(temp,path,true);
    }
    static async Task Schedule(bool create){
        string name="Diagnostics-Central-"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        string exe=Path.Combine(Environment.SystemDirectory,"schtasks.exe");
        string[] args=create?["/Create","/TN",name,"/TR","\""+Environment.ProcessPath+"\" --tick","/SC","MINUTE","/MO","15","/F"]:["/Delete","/TN",name,"/F"];
        await Engine.Run(exe,args,default,30);
    }
    static async Task Capture(string mode){
        if(Queue().Length>=100)throw new IOException("Queue full");
        var scan=new Scan{Type=mode};
        await Rules.Auto(scan);
        if(!scan.Rows.Any(x=>x.Source=="Win32_Processor"&&!Analysis.Gap(x)))throw new InvalidDataException("No CPU inventory");
        var extra=await Engine.PS(@"$p=Get-CimInstance Win32_ComputerSystemProduct;$s=Get-CimInstance Win32_ComputerSystem;$os=Get-CimInstance Win32_OperatingSystem;@{uuid=$p.UUID;kind=$(if($os.ProductType -gt 1){'Server'}elseif($s.PCSystemType -eq 2){'Laptop'}else{'Workstation'})}|ConvertTo-Json -Compress",default);
        var nics=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
            .Select(n=>new{mac=n.GetPhysicalAddress().ToString(),ips=n.GetIPProperties().UnicastAddresses.Where(a=>a.Address.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork).Select(a=>a.Address.ToString())}).ToArray();
        var decisions=Diagnosis.Review(scan).Select(r=>new{r.Component,r.Issue,r.Source,r.Value,r.Expected,r.Cause,r.Confidence,r.Severity,priority=Diagnosis.Priority(r),
            action=Diagnosis.Next(r),replacement=Diagnosis.Replacement(r),upgrade=Diagnosis.Upgrade(r),verify=Procedure.For(r).Verify});
        Save(Path.Combine(Home,$"{DateTime.UtcNow.Ticks}-{scan.Id}.queue"),new{version=Version,scan,at=scan.Started.ToUniversalTime(),machine=JsonSerializer.Deserialize<JsonElement>(extra),nics,decisions,
            assessment=Analysis.Assess(scan),conclusion=Diagnosis.Summary(scan),coverage=Scoring.Ratio(scan)});
    }
    static async Task Sync(Settings c,bool rotate){
        var handler=new SocketsHttpHandler{AllowAutoRedirect=false};
        if(!string.IsNullOrEmpty(c.Ca)){
            var policy=new X509ChainPolicy{TrustMode=X509ChainTrustMode.CustomRootTrust,DisableCertificateDownloads=true,RevocationMode=X509RevocationMode.NoCheck};
            policy.CustomTrustStore.Add(X509CertificateLoader.LoadCertificate(Convert.FromBase64String(c.Ca)));
            handler.SslOptions.CertificateChainPolicy=policy;
        }
        using var client=new HttpClient(handler){BaseAddress=new Uri(c.Server),Timeout=TimeSpan.FromSeconds(35)};
        async Task Send(string route,string key,HttpContent data){
            stage=route;
            await data.LoadIntoBufferAsync();
            using var request=new HttpRequestMessage(HttpMethod.Post,"api/agent/"+c.Id+"/"+route){Content=data};
            request.Headers.Authorization=new("Bearer",key);
            using var response=await client.SendAsync(request);
            response.EnsureSuccessStatusCode();
            Log($"{route} HTTP {(int)response.StatusCode}");
        }
        if(c.Ticket!=null){
            await Send("enroll",c.Ticket,JsonContent.Create(new{key=c.Key,name=Environment.MachineName,version=Version}));
            c=c with{Ticket=null};Save(Config,c);
        }
        if(rotate&&c.Pending==null){c=c with{Pending=Secret()};Save(Config,c);}
        if(c.Pending!=null){
            try{await Send("rotate",c.Key,JsonContent.Create(new{key=c.Pending}));}
            catch(HttpRequestException e)when(e.StatusCode==System.Net.HttpStatusCode.Unauthorized){await Send("heartbeat",c.Pending,JsonContent.Create(new{version=Version}));}
            c=c with{Key=c.Pending,Pending=null};Save(Config,c);
        }
        await Send("heartbeat",c.Key,JsonContent.Create(new{version=Version}));
        foreach(var file in Queue()){
            stage="decrypt queued report";
            var data=new ByteArrayContent(Read(file));
            data.Headers.ContentType=new("application/json");
            await Send("reports",c.Key,data);
            stage="remove acknowledged report";
            File.Delete(file);
        }
    }
    static string CentralServer {
        get{
            var address=Environment.GetEnvironmentVariable("DIAGNOSTICS_SERVER", EnvironmentVariableTarget.Machine);
            if(!Uri.TryCreate(address,UriKind.Absolute,out var server) || server.Scheme!="https" ||
               server.HostNameType!=UriHostNameType.Dns || server.UserInfo!="" || server.PathAndQuery!="/" || server.Fragment!="")
                throw new InvalidOperationException("Configure a machine-level DIAGNOSTICS_SERVER HTTPS origin");
            return server.AbsoluteUri;
        }
    }
    static async Task<int> Main(string[] args){
        if(args.Length==0 || args[0] is "--help" or "-h" or "/?"){
            Console.WriteLine("Diagnostics-Agent "+Version+"  --status | --tick | --sync | --quick | --full | --rotate | --install <config> | --uninstall");
            Console.WriteLine("Use the installation identity. SYSTEM log: %ProgramData%\\Diagnostics\\Logs\\agent.log");
            return args.Length==0?3:0;
        }
        if(args[0] is not ("--msi-setup" or "--msi-remove" or "--install" or "--status" or "--quick" or "--full" or "--sync" or "--tick" or "--rotate" or "--uninstall")){
            Console.Error.WriteLine("Unsupported operation. Use --help.");return 3;
        }
        try{
            Directory.CreateDirectory(Home);
            Engine.Home=Home;
            stage="lock";
            using var gate=File.Open(Path.Combine(Home,"agent.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            string mode=args.FirstOrDefault();
            stage="configuration";
            Log(mode=="--tick"?"scheduled tick":"agent invocation");
            if(mode is "--msi-setup" or "--msi-remove")return await ManageComputer(mode=="--msi-remove",gate);
            bool automatic=SystemAccount && File.Exists(Automatic);
            if(mode=="--tick" && automatic && !File.Exists(Config))await EnrollComputer();
            if(mode=="--install"&&!File.Exists(Config)){
                using var config=JsonDocument.Parse(File.ReadAllBytes(args.Length>1?args[1]:"agent.json"));
                var o=config.RootElement;
                var url=new Uri(o.GetProperty("server").GetString());
                if(url.Scheme!="https"||url.UserInfo!=""||url.AbsolutePath!="/"||url.Query!=""||url.Fragment!="")return Fail("Invalid HTTPS server URL.");
                var ticket=Console.ReadLine()?.Trim();
                if(string.IsNullOrEmpty(ticket))return Fail("Missing enrollment ticket.");
                var c=new Settings(url.AbsoluteUri,o.GetProperty("id").GetGuid(),Secret(),ticket,Math.Clamp(o.GetProperty("hours").GetInt32(),1,168),
                    o.TryGetProperty("rootDerBase64",out var ca)?ca.GetString():null,DateTime.UtcNow.AddMinutes(Random.Shared.Next(1,121)),!args.Contains("--manual"));
                if(c.Scheduled)await Schedule(true);
                Save(Config,c);
            }
            if(!File.Exists(Config))return mode=="--uninstall"?0:Fail("agent.dpapi missing in active profile. Check installation identity. Do not re-enroll.");
            var state=JsonSerializer.Deserialize<Settings>(Read(Config));
            Log($"queued={Queue().Length} enrolled={state.Ticket==null} due={state.Due:O}");
            switch(mode){
                case "--uninstall":
                    
                    if(Queue().Length>0&&!args.Contains("--discard"))return Fail("Unsent reports preserved.",5);
                    if(state.Scheduled)await Schedule(false);
                    foreach(var file in Queue())File.Delete(file);
                    File.Delete(Config);return 0;
                case "--status":Console.WriteLine(JsonSerializer.Serialize(new{state.Id,Version,state.Due,state.Scheduled,queued=Queue().Length,enrolled=state.Ticket==null}));return 0;
                case "--tick":if(!automatic)await Task.Delay(Random.Shared.Next(1,90001));break;
                case "--quick":case "--full":case "--install":case "--sync":case "--rotate":break;
                default:return Fail("Unsupported agent operation.");
            }
            if(mode=="--tick" && state.Ticket!=null){
                try{await Sync(state,false);}
                catch(HttpRequestException e) when(automatic && e.StatusCode==System.Net.HttpStatusCode.Unauthorized){
                    state=await EnrollComputer(state);
                    await Sync(state,false);
                }
                state=JsonSerializer.Deserialize<Settings>(Read(Config));
            }
            if(mode is "--quick" or "--full"||mode=="--tick"&&state.Due<=DateTime.UtcNow){
                stage="scan";
                Log(mode=="--full"?"Full scan":"Quick scan");
                try{await Capture(mode=="--full"?"Full":"Quick");}
                catch(Exception error){
                    Log($"scan failed {error.GetType().Name} {Explain(error)}");
                    await Sync(state,false);stage="scan";throw;
                }
                stage="save schedule";
                var due=automatic?state.Due.AddDays(1):DateTime.UtcNow.AddHours(state.Hours).AddMinutes(Random.Shared.Next(0,16));
                if(due<=DateTime.UtcNow)due=DateTime.UtcNow.AddDays(1);
                state=state with{Due=due};Save(Config,state);
            }
            await Sync(state,mode=="--rotate");Log($"exit=0 queued={Queue().Length}");return 0;
        }catch(Exception e){return Fail($"{e.GetType().Name} 0x{e.HResult:X8} {Explain(e)}",e is HttpRequestException or TaskCanceledException?4:3);}
    }
}
