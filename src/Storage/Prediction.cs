using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text.RegularExpressions;
static class Prediction
{
    // IOCTL_STORAGE_PREDICT_FAILURE is FILE_ANY_ACCESS. No data I/O, enablement or configuration commands.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,nint security,uint mode,uint flags,nint template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle,uint code,nint input,int inputLength,[Out]byte[] result,int size,out int returned,nint async);
    internal static Finding Interpret(int disk,int error,int size,uint predicted)
    {
        var key="Disk "+disk+" • Windows failure prediction";
        if(error!=0||size!=516){
            string reason=error switch{5=>"Access denied",1 or 50=>"Unsupported by storage stack",0=>"Incomplete response",1460=>"Query timed out",_=>"Windows error "+error};
            return new("Storage",key,reason,"Storage prediction","UNKNOWN","Complete device response","Driver, controller or access limitation","Check administrator access and controller-specific member diagnostics");
        }
        return predicted!=0?new("Storage",key,"Failure predicted","Storage prediction","CRITICAL","No failure predicted","Disk or controller reports imminent failure","Verify backups immediately and identify the affected physical member"):
            new("Storage",key,"No failure predicted","Storage prediction","INFORMATION","No failure predicted","Windows-visible disk only","Check underlying physical disks separately");
    }
    static Finding Read(int disk)
    {
        using var handle=CreateFileW(@"\\.\PhysicalDrive"+disk,0,3,0,3,0,0);
        if(handle.IsInvalid)return Interpret(disk,Marshal.GetLastWin32Error(),0,0);
        var output=new byte[516];
        bool ok=DeviceIoControl(handle,0x002D1100,0,0,output,output.Length,out var count,0);
        return Interpret(disk,ok?0:Marshal.GetLastWin32Error(),ok?count:0,BitConverter.ToUInt32(output));
    }
    public static async Task Collect(Scan scan,CancellationToken token)
    {
        var inventory=scan.Rows.FirstOrDefault(r=>r.Issue=="Win32_DiskDrive")?.Value??"";
        foreach(var disk in Regex.Matches(inventory,@"(?m)^Index=(\d{1,5})\s*\|").Select(m=>int.Parse(m.Groups[1].Value)).Distinct().Take(64)){
            token.ThrowIfCancellationRequested();
            try{scan.Rows.Add(await Task.Run(()=>Read(disk),token).WaitAsync(TimeSpan.FromSeconds(4),token));}
            catch(TimeoutException){scan.Rows.Add(Interpret(disk,1460,0,0));break;}
        }
    }
}
