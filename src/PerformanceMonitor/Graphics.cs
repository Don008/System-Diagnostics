static class GraphicsSamples
{
    public static async Task Capture(Sample sample)
    {
        var exe=Vendor.Nvidia();if(exe==null)return;
        try{
            var text=await Engine.Run(exe,["--query-gpu=index,utilization.gpu,temperature.gpu,memory.used","--format=csv,noheader,nounits"],default,4);
            var rows=text.Split('\n').Select(r=>r.Split(',')).Where(r=>r.Length==4).ToArray();
            if(rows.Length==0)return;
            for(int i=1;i<=3;i++){
                string key=new[]{"GPU %","GPU °C","GPU MiB"}[i-1];
                var values=new List<int>();
                foreach(var r in rows){
                    if(int.TryParse(r[0],out var id)&&int.TryParse(r[i],out var v)){
                        sample.Values[$"Adapter {id} {key}"]=v;values.Add(v);
                    }
                }
                if(values.Count==rows.Length)sample.Values[key]=i==3?values.Sum():values.Max();
            }
        }catch(Exception e){Engine.Log(e);}
    }
}
