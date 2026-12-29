using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
record Adapter(string Uuid,string Bus,string Model,int? Temperature,int? Slowdown);
static class Thermal
{
    public static int Cutoff(int user,int? slowdown)=>slowdown is >=40 and <=125?Math.Min(user,slowdown.Value-5):user;
    public static List<Adapter> Parse(string xml)
    {
        using var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Ignore,XmlResolver=null,MaxCharactersInDocument=4194304});
        return XDocument.Load(reader).Descendants("gpu").Select(x=>{
            int? Degrees(string key){
                var text=x.Element("temperature")?.Element(key)?.Value??"";
                var m=Regex.Match(text,@"^\s*(\d+)\s*C\s*$");
                return m.Success&&int.TryParse(m.Groups[1].Value,out var value)?value:null;
            }
            return new Adapter(x.Element("uuid")?.Value,x.Element("pci")?.Element("pci_bus_id")?.Value,x.Element("product_name")?.Value,Degrees("gpu_temp"),Degrees("gpu_temp_slow_threshold"));
        }).ToList();
    }
    public static async Task<List<Adapter>> Read(CancellationToken token)=>Parse(await Engine.Run(Vendor.Nvidia(),["-q","-x"],token,6));
    public static bool Safe(List<Adapter> cards,int count,int limit)=>count>0&&cards.Count==count&&cards.Select(x=>x.Uuid).Distinct().Count()==count&&cards.All(x=>!string.IsNullOrEmpty(x.Uuid)&&x.Uuid.StartsWith("GPU-")&&x.Temperature>0&&x.Temperature<Cutoff(limit,x.Slowdown));
    public static void Record(Scan s,List<Adapter> cards)
    {
        foreach(var gpu in cards){
            int limit=Cutoff(85,gpu.Slowdown);
            s.Rows.Add(new("GPU",$"{gpu.Model} • {gpu.Bus} • {gpu.Uuid}",$"{gpu.Temperature?.ToString()??"N/A"} °C • slowdown {gpu.Slowdown?.ToString()??"N/A"} °C","NVIDIA-SMI XML",gpu.Temperature is null or <=0?"UNKNOWN":gpu.Temperature>=limit?"WARNING":"INFORMATION","Below "+limit+" °C","Check workload and cooling if elevated","Confirm airflow and repeat at idle"));
        }
        int expected=s.Rows.Count(r=>r.Issue.StartsWith("NVIDIA PCI"));
        if(cards.Count==0||(s.Rows.Any(r=>r.Source=="Win32_PnPEntity")&&expected!=cards.Count))s.Rows.Add(new("GPU","Driver visibility differs from PnP",$"{expected} enabled PCI entries, {cards.Count} NVIDIA-SMI adapters","PnP / NVIDIA-SMI","UNKNOWN","Check each PCI identity","Disabled, missing driver or virtualized adapter","Validate adapter assignments before benchmarking"));
    }
}
