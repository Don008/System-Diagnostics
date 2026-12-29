static class Safety
{
    public static bool Memory(int mib,ulong physical,ulong commit)
    {
        if(mib is <16 or >1024)return false;
        ulong bytes=(ulong)mib<<20;
        return bytes<=physical/8&&physical>=bytes+(2UL<<30)&&commit>=bytes+(1UL<<30);
    }
    public static bool Space(long free,long total,long additional)=>total>0&&free<=total&&additional>=0&&free>=additional&&free-additional>=Math.Max(10L<<30,Math.Ceiling(total*.15));
    public static FileStream Temporary(string file)=>new(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose|FileOptions.WriteThrough);
    public static async Task Watch(CancellationTokenSource group,Func<CancellationToken,Task> guard,Action tick,int delay=1500)
    {
        var ct=group.Token;
        try{
            while(!ct.IsCancellationRequested){
                tick();await Task.Delay(delay,ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                await guard(ct).ConfigureAwait(false);
            }
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        finally{group.Cancel();}
    }
}
