using System.Buffers;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Principal;
using System.Security.AccessControl;

static partial class Agent
{
    const string TaskName="Diagnostics-Central-System";
    static string Automatic=>Path.Combine(Home,"computer-enrollment");
    static string LogDirectory(){
        if(!SystemAccount)return Home;
        var root=Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        foreach(var sid in new[]{"S-1-5-18","S-1-5-32-544"})
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid),FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        foreach(var part in new[]{"Diagnostics","Logs"}){
            var dir=new DirectoryInfo(Path.Combine(root,part));
            if(!dir.Exists)dir.Create(acl);
            if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException();
            root=dir.FullName;
        }
        return root;
    }
    record KerberosReply(byte[] Reply,byte[] Grant);
    record MachineGrant(Guid Id,string Ticket);
    static async Task<Settings> EnrollComputer(Settings previous=null){
        stage="Kerberos machine authorization";
        if(!SystemAccount)throw new UnauthorizedAccessException();
        using var auth=new NegotiateAuthentication(new NegotiateAuthenticationClientOptions{
            Package="Kerberos",TargetName="HTTP/"+new Uri(CentralServer).Host,
            RequireMutualAuthentication=true,RequiredProtectionLevel=ProtectionLevel.EncryptAndSign,
            AllowedImpersonationLevel=TokenImpersonationLevel.Identification
        });
        var token=auth.GetOutgoingBlob(ReadOnlySpan<byte>.Empty,out var status);
        if(status!=NegotiateAuthenticationStatusCode.ContinueNeeded || token==null)throw new UnauthorizedAccessException();
        using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false}){
            BaseAddress=new Uri(CentralServer),Timeout=TimeSpan.FromSeconds(40)};
        using var content=new ByteArrayContent(token);
        content.Headers.ContentType=new("application/octet-stream");
        using var response=await client.PostAsync("api/computer/enroll",content);
        response.EnsureSuccessStatusCode();
        var reply=await response.Content.ReadFromJsonAsync<KerberosReply>();
        auth.GetOutgoingBlob(reply.Reply,out status);
        if(status!=NegotiateAuthenticationStatusCode.Completed || !auth.IsMutuallyAuthenticated ||
            !auth.IsEncrypted || auth.Package!="Kerberos")throw new UnauthorizedAccessException();
        var buffer=new ArrayBufferWriter<byte>();
        if(auth.Unwrap(reply.Grant,buffer,out var encrypted)!=NegotiateAuthenticationStatusCode.Completed || !encrypted)
            throw new UnauthorizedAccessException();
        var grant=JsonSerializer.Deserialize<MachineGrant>(buffer.WrittenSpan,JsonSerializerOptions.Web);
        if(grant.Id==Guid.Empty || grant.Ticket?.Length!=54 || (previous!=null && previous.Id!=grant.Id))
            throw new InvalidDataException();
        var state=new Settings(CentralServer,grant.Id,previous?.Key??Secret(),grant.Ticket,24,null,DateTime.UtcNow,true);
        Save(Config,state);
        return state;
    }
    static async Task<int> ManageComputer(bool remove,FileStream gate){
        stage=remove?"MSI removal":"MSI setup";
        if(!SystemAccount || !Environment.Is64BitProcess ||
           !string.Equals(Environment.ProcessPath,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
             "Diagnostics Central Agent","Diagnostics-Agent.exe"),StringComparison.OrdinalIgnoreCase))
            return Fail("Expected installed x64 SYSTEM agent.");
        var tool=Path.Combine(Environment.SystemDirectory,"schtasks.exe");
        dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        scheduler.Connect();
        dynamic root=scheduler.GetFolder(@"\");
        dynamic task=null;
        try{task=root.GetTask(TaskName);}
        catch(Exception e) when(e.HResult==unchecked((int)0x80070002)){}
        if(task!=null){
            dynamic def=task.Definition;
            string user=def.Principal.UserId;
            if(def.Actions.Count!=1 || !string.Equals(((string)def.Actions[1].Path).Trim('"'),Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)
                || def.Actions[1].Arguments!="--tick" || user.ToUpperInvariant() is not ("SYSTEM" or "S-1-5-18" or @"NT AUTHORITY\SYSTEM"))
                return Fail("Unrelated task. No changes made.");
        }
        if(remove){
            if(Queue().Length!=0)return Fail("Upload pending reports before removal.",5);
            if(task!=null)root.DeleteTask(TaskName,0);
            Log("MSI removed task. Protected identity retained for reinstall.");
            return 0;
        }
        _=CentralServer;
        if(File.Exists(Config)){
            var prior=JsonSerializer.Deserialize<Settings>(Read(Config));
            if(prior.Id==Guid.Empty || !prior.Scheduled ||
                !string.Equals(prior.Server,CentralServer,StringComparison.OrdinalIgnoreCase))
                return Fail("Existing agent requires review.");
            Log("Preserving existing identity.");
        }else if(!File.Exists(Automatic)){
            if(task!=null || Queue().Length>0)return Fail("Existing installation missing identity. Review before enrollment.");
            File.WriteAllText(Automatic,"Kerberos");
        }
        if(task==null)
            await Engine.Run(tool,["/Create","/TN",TaskName,"/TR","\""+Environment.ProcessPath+"\" --tick",
                "/RU","SYSTEM","/SC","MINUTE","/MO","15"],default,30);
        Log("MSI task ready. Starting synchronization.");
        gate.Dispose();
        try{await Engine.Run(tool,["/Run","/TN",TaskName],default,30);}
        catch{Log("Immediate task launch failed. Next scheduled tick will retry.");}
        return 0;
    }
}
