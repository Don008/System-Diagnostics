using System.Runtime.InteropServices;
[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

// The loader and ICD must be installed by the graphics vendor. Never install or replace them.
static class OpenCl
{
    const string Lib="OpenCL.dll";
    [DllImport(Lib)] static extern int clGetPlatformIDs(uint count,[Out] nint[] data,out uint total);
    [DllImport(Lib)] static extern int clGetDeviceIDs(nint platform,ulong type,uint count,[Out] nint[] data,out uint total);
    [DllImport(Lib)] static extern int clGetDeviceInfo(nint device,uint field,nuint size,[Out] byte[] data,out nuint actual);
    [DllImport(Lib)] static extern nint clCreateContext(nint props,uint count,nint[] devices,nint notify,nint user,out int error);
    [DllImport(Lib)] static extern nint clCreateCommandQueue(nint context,nint device,ulong props,out int error);
    [DllImport(Lib)] static extern nint clCreateBuffer(nint context,ulong flags,nuint size,nint host,out int error);
    [DllImport(Lib)] static extern nint clCreateProgramWithSource(nint context,uint count,ref nint source,nint lengths,out int error);
    [DllImport(Lib)] static extern int clBuildProgram(nint program,uint count,nint[] devices,nint options,nint callback,nint user);
    [DllImport(Lib)] static extern nint clCreateKernel(nint program,string name,out int error);
    [DllImport(Lib)] static extern int clSetKernelArg(nint kernel,uint index,nuint size,ref nint value);
    [DllImport(Lib)] static extern int clEnqueueNDRangeKernel(nint queue,nint kernel,uint dims,nint offset,ref nuint globalSize,nint localSize,uint waits,nint events,nint result);
    [DllImport(Lib)] static extern int clEnqueueReadBuffer(nint queue,nint buffer,uint blocking,nuint offset,nuint size,[Out]uint[] data,uint waits,nint events,nint result);
    [DllImport(Lib)] static extern int clReleaseContext(nint handle);
    [DllImport(Lib)] static extern int clReleaseCommandQueue(nint handle);
    [DllImport(Lib)] static extern int clReleaseMemObject(nint handle);
    [DllImport(Lib)] static extern int clReleaseKernel(nint handle);
    [DllImport(Lib)] static extern int clReleaseProgram(nint handle);

    public record Card(nint Id,string Name);
    static void Check(int rc){if(rc!=0)throw new InvalidOperationException("OpenCL status "+rc);}
    public static List<Card> Cards(){
        var cards=new List<Card>();
        try{
            if(Vendor.Nvidia()==null||!File.Exists(Path.Combine(Environment.SystemDirectory,Lib)))return cards;
            var platforms=new nint[16];Check(clGetPlatformIDs(16,platforms,out _));
            foreach(var platform in platforms.Where(x=>x!=0)){
                var devices=new nint[32];
                if(clGetDeviceIDs(platform,4,32,devices,out _)!=0)continue;
                foreach(var dev in devices.Where(x=>x!=0)){
                    string Info(uint key){
                        byte[] a=new byte[1024];Check(clGetDeviceInfo(dev,key,1024,a,out _));
                        return Encoding.UTF8.GetString(a).TrimEnd('\0');
                    }
                    if(Info(0x102C).Contains("NVIDIA",StringComparison.OrdinalIgnoreCase))
                        cards.Add(new(dev,$"OpenCL #{cards.Count} • "+Info(0x102B)));
                }
            }
        }catch(Exception e){Engine.Log(e);cards.Clear();}
        return cards;
    }
    public static async Task Thermal(int limit,int count,CancellationToken ct){
        if(!global::Thermal.Safe(await global::Thermal.Read(ct),count,limit))throw new IOException("GPU thermal guard");
    }
    public static long Verify(Card card,bool compute,bool memory,Action<Action> loop,CancellationToken ct){
        var devices=new[]{card.Id};
        nint context=0,queue=0,buffer=0,program=0,kernel=0;
        long verified=0;
        try{
            context=clCreateContext(0,1,devices,0,0,out int rc);Check(rc);
            queue=clCreateCommandQueue(context,card.Id,0,out rc);Check(rc);
            nuint words=memory?4194304u:65536u;
            buffer=clCreateBuffer(context,1,words*4,0,out rc);Check(rc);
            int iterations=compute?64:0;
            string source="__kernel void verify(__global uint* result, uint seed){uint i=get_global_id(0);uint x=i^seed;for(int j=0;j<"+iterations+";j++)x=x*1664525u+1013904223u;result[i]=x;}";
            var ptr=Marshal.StringToHGlobalAnsi(source);
            try{program=clCreateProgramWithSource(context,1,ref ptr,0,out rc);Check(rc);}
            finally{Marshal.FreeHGlobal(ptr);}
            Check(clBuildProgram(program,1,devices,0,0,0));
            kernel=clCreateKernel(program,"verify",out rc);Check(rc);
            Check(clSetKernelArg(kernel,0,8,ref buffer));
            uint[] result=new uint[words];
            uint seed=0xAAAAAAAA;
            // The kernel's recurrence is affine modulo 2^32. Compute reference coefficients once.
            uint mul=1,add=0;
            for(int j=0;j<iterations;j++){mul=unchecked(mul*1664525u);add=unchecked(add*1664525u+1013904223u);}
            loop(()=>{
                nint value=(nint)seed;
                Check(clSetKernelArg(kernel,1,4,ref value));
                Check(clEnqueueNDRangeKernel(queue,kernel,1,0,ref words,0,0,0,0));
                Check(clEnqueueReadBuffer(queue,buffer,1,0,words*4,result,0,0,0));
                for(uint i=0;i<result.Length;i++){
                    if((i&65535)==0&&ct.IsCancellationRequested)return;
                    if(result[i]!=unchecked((i^seed)*mul+add))throw new ArithmeticException("GPU mismatch");
                }
                verified+=result.Length;seed=~seed;
            });
            return verified;
        }finally{
            if(kernel!=0)clReleaseKernel(kernel);
            if(program!=0)clReleaseProgram(program);
            if(buffer!=0)clReleaseMemObject(buffer);
            if(queue!=0)clReleaseCommandQueue(queue);
            if(context!=0)clReleaseContext(context);
        }
    }
}
