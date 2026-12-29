using System.Buffers;
using System.Net.Security;
using System.Security.Principal;
using System.Text.RegularExpressions;

static class MachineEnrollment
{
    internal static bool Eligible(string group,string account,Func<string,bool> member){
        var domain=Environment.GetEnvironmentVariable("DIAGNOSTICS_DOMAIN_SID");
        return !string.IsNullOrEmpty(domain) && group.StartsWith(domain+"-",StringComparison.Ordinal)
            && account.StartsWith(domain+"-",StringComparison.Ordinal)
            && member(group) && !member(domain+"-516") && !member(domain+"-521")
            && !member(domain+"-498") && !member("S-1-5-9");
    }

    public static async Task Handle(HttpContext ctx,HttpClient backend){
        var request=ctx.Request;
        var response=ctx.Response;
        response.Headers.CacheControl="no-store";
        response.StatusCode=403;
        var group=Environment.GetEnvironmentVariable("DIAGNOSTICS_COMPUTER_GROUP_SID");
        var secretFile=Environment.GetEnvironmentVariable("DIAGNOSTICS_GATEWAY_KEY_FILE");
        var stage="request";
        try{
            if(request.Method!="POST" || request.ContentLength is >131072){
                response.StatusCode=400;return;
            }
            if(!OperatingSystem.IsWindows() || string.IsNullOrEmpty(group) || !File.Exists(secretFile)){
                stage="server-policy";response.StatusCode=503;return;
            }
            // v1.1.0 uses a raw Kerberos token. HTTP Negotiate uses Authorization on one HTTP/1.1 connection.
            var header=request.Headers.Authorization.ToString();
            bool http=header.Length>0;
            byte[] token;
            if(http){
                if(request.Protocol!="HTTP/1.1" || request.ContentLength is >0 ||
                   !header.StartsWith("Negotiate ",StringComparison.OrdinalIgnoreCase)){
                    response.StatusCode=400;return;
                }
                try{token=Convert.FromBase64String(header[10..]);}
                catch(FormatException){response.StatusCode=400;return;}
            }else{
                if(request.ContentLength is not >0){
                    response.StatusCode=401;response.Headers.WWWAuthenticate="Negotiate";return;
                }
                if(!string.IsNullOrEmpty(request.ContentType) &&
                   !string.Equals(request.ContentType,"application/octet-stream",StringComparison.OrdinalIgnoreCase)){
                    response.StatusCode=415;return;
                }
                token=new byte[(int)request.ContentLength.Value];
                await request.Body.ReadExactlyAsync(token,ctx.RequestAborted);
            }
            if(token.Length==0){response.StatusCode=400;return;}
            stage="kerberos";
            var items=ctx.Features.Get<Microsoft.AspNetCore.Connections.Features.IConnectionItemsFeature>()!.Items;
            var session=(KerberosSession)items[typeof(KerberosSession)]!;
            if(!session.Step(token,http,out var completed,out var reply,out var status)){
                stage="kerberos-"+status;
                if(status==NegotiateAuthenticationStatusCode.ContinueNeeded && reply is {Length:>0}){
                    response.StatusCode=401;
                    response.Headers.WWWAuthenticate="Negotiate "+Convert.ToBase64String(reply);
                }
                return;
            }
            using var auth=completed!;
            if(!auth.IsAuthenticated || auth.Package!="Kerberos" || !auth.IsEncrypted)return;
            if(http && reply is {Length:>0})response.Headers.WWWAuthenticate="Negotiate "+Convert.ToBase64String(reply);
            stage="computer-group";
            using var identity=auth.RemoteIdentity as WindowsIdentity;
            if(identity?.User==null || !identity.IsAuthenticated || !identity.User.IsAccountSid())return;
            var principal=new WindowsPrincipal(identity);
            if(!Eligible(group,identity.User.Value,sid=>OperatingSystem.IsWindows() && principal.IsInRole(new SecurityIdentifier(sid))))return;
            var parts=identity.Name.Split('\\');
            if(parts.Length!=2 || !parts[0].Equals(Environment.GetEnvironmentVariable("DIAGNOSTICS_NETBIOS_DOMAIN"),StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(parts[1],@"\A[A-Za-z0-9][A-Za-z0-9-]{0,14}\$\z"))return;
            stage="gateway";
            using var msg=new HttpRequestMessage(HttpMethod.Post,"internal/computer");
            msg.Headers.Add("X-Diagnostics","1");
            msg.Headers.Add("X-Diagnostics-Gateway",File.ReadAllText(secretFile).Trim());
            var body=JsonContent.Create(new {sid=identity.User.Value,name=parts[1][..^1].ToUpperInvariant()});
            await body.LoadIntoBufferAsync();
            msg.Content=body;
            stage="invitation";
            using var result=await backend.SendAsync(msg,ctx.RequestAborted);
            if(!result.IsSuccessStatusCode){response.StatusCode=(int)result.StatusCode;return;}
            stage="seal";
            var grant=await result.Content.ReadAsByteArrayAsync(ctx.RequestAborted);
            var buffer=new ArrayBufferWriter<byte>();
            if(auth.Wrap(grant,buffer,true,out var encrypted)!=NegotiateAuthenticationStatusCode.Completed || !encrypted)return;
            response.StatusCode=200;
            await response.WriteAsJsonAsync(new {reply=reply??Array.Empty<byte>(),grant=buffer.WrittenMemory.ToArray()},ctx.RequestAborted);
        }catch(Exception) when(!response.HasStarted){
            response.StatusCode=stage is "kerberos" or "computer-group" ? 403 : 503;
        }finally{
            Console.Error.WriteLine($"{DateTimeOffset.UtcNow:O} enrollment peer={ctx.Connection.RemoteIpAddress} stage={stage} status={response.StatusCode}");
        }
    }
}


// The context is never shared across connections or retained after authorization.
sealed class KerberosSession:IDisposable {
    NegotiateAuthentication? pending;
    long deadline;
    int rounds;
    public void Dispose(){pending?.Dispose();pending=null;}
    public bool Step(byte[] token,bool http,out NegotiateAuthentication? completed,out byte[]? reply,
                     out NegotiateAuthenticationStatusCode status){
        lock(this){
            completed=null;
            if(pending!=null && (!http || Environment.TickCount64>=deadline || rounds>=4))Dispose();
            if(pending==null){
                pending=new NegotiateAuthentication(new NegotiateAuthenticationServerOptions{
                    Package="Kerberos",RequiredProtectionLevel=ProtectionLevel.EncryptAndSign
                });
                deadline=Environment.TickCount64+15000;
                rounds=0;
            }
            rounds++;
            try{reply=pending.GetOutgoingBlob(token,out status);}
            catch{Dispose();throw;}
            if(status==NegotiateAuthenticationStatusCode.Completed){
                completed=pending;pending=null;return true;
            }
            if(status!=NegotiateAuthenticationStatusCode.ContinueNeeded || reply is not {Length:>0})Dispose();
            return false;
        }
    }
}
