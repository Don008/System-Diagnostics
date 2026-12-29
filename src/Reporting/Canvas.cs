using PdfSharp.Drawing;
using PdfSharp.Pdf;
using System.Globalization;
using System.Text.RegularExpressions;

// Layout in 794 x 1123 design units. Emit the same vector primitives to both formats.
sealed partial class Dashboard : IDisposable
{
    const string Navy="#112C4D", Text="#173451", Sub="#506783", Border="#DCE5EF", Tint="#F2F6FB", White="#FFFFFF", Green="#087B60", Amber="#AF5900", Red="#BC3245", Gray="#697B92", Blue="#1B63BD", Teal="#00868D", Purple="#6954AC";
    const string NA="N/A";
    readonly Scan s;
    readonly List<Scan> history;
    readonly DateTime generated=DateTime.Now;
    readonly PdfDocument doc=new();
    readonly List<StringBuilder> sheets=[];
    readonly Dictionary<(double,bool),XFont> fonts=new();
    XGraphics g;
    StringBuilder svg=>sheets[^1];
    static string E(string t)=>System.Net.WebUtility.HtmlEncode(t??"");
    static string F(double d)=>d.ToString("0.##",CultureInfo.InvariantCulture);
    static string Num(double? d)=>d.HasValue&&double.IsFinite(d.Value)?F(d.Value):NA;
    static string Color(string state)=>state switch{"PASS" or "Healthy"=>Green,"WARNING" or "Requires monitoring" or "Requires maintenance" or "Requires hardware upgrade"=>Amber,"CRITICAL" or "Requires hardware replacement"=>Red,_=>Gray};
    static XColor C(string h)=>XColor.FromArgb(Convert.ToInt32(h[1..3],16),Convert.ToInt32(h[3..5],16),Convert.ToInt32(h[5..],16));
    static XSolidBrush Brush(string h)=>new(C(h));
    XFont Font(double size,bool bold){
        if(!fonts.TryGetValue((size,bold),out var font))fonts[(size,bold)]=font=new XFont("Segoe UI",size,bold?XFontStyleEx.Bold:XFontStyleEx.Regular);
        return font;
    }
    static string Clean(string value)=>Regex.Replace(value??NA,@"\s+"," ").Trim();
    double Width(string t,double size,bool bold)=>g.MeasureString(t,Font(size,bold)).Width;
    List<string> Wrap(string value,double max,double size=13,bool bold=false){
        var result=new List<string>();
        foreach(var paragraph in value.Replace("\r","").Split('\n')){
            var line="";
            foreach(var word in Clean(paragraph).Split(' ')){
                var temp=line.Length==0?word:line+" "+word;
                if(Width(temp,size,bold)<=max){line=temp;continue;}
                if(line.Length>0)result.Add(line);
                line=word;
                while(Width(line,size,bold)>max){
                    int n=Math.Max(1,Math.Min(line.Length-1,(int)(max/size)));
                    result.Add(line[..n]);line=line[n..];
                }
            }
            if(line.Length>0)result.Add(line);
        }
        return result;
    }
    void T(double x,double y,string label,double size=13,string color=Text,bool bold=false,double max=0,string align="start"){
        var t=Clean(label);var full=t;
        if(max>0){
            while(size>10&&Width(t,size,bold)>max)size-=.5;
            if(Width(t,size,bold)>max){
                int l=0,h=t.Length;
                while(h-l>1){var i=(l+h)/2;if(Width(t[..i]+"…",size,bold)<max)l=i;else h=i;}
                t=t[..l]+"…";
            }
        }
        double w=Width(t,size,bold);
        double left=x-(align=="middle"?w/2:align=="end"?w:0);
        g.DrawString(t,Font(size,bold),Brush(color),left,y+size);
        svg.Append($"<text x='{F(x)}' y='{F(y+size)}' fill='{color}' font-size='{F(size)}' font-weight='{(bold?700:400)}' text-anchor='{align}'><title>{E(full)}</title>{E(t)}</text>");
    }
    void Mid(double x,double y,string t,double sz=13,string col=Text,bool b=false,double max=0)=>T(x,y,t,sz,col,b,max,"middle");
    void End(double x,double y,string t,double sz=13,string col=Text,bool b=false,double max=0)=>T(x,y,t,sz,col,b,max,"end");
    void Box(double x,double y,double w,double h,string color=White,double r=10,string border=null,string tip=null){
        if(w<=0||h<=0)return;
        r=Math.Min(r,Math.Min(w,h)/2);
        var pen=border==null?null:new XPen(C(border),1);
        if(r>0)g.DrawRoundedRectangle(pen,Brush(color),x,y,w,h,r*2,r*2);
        else g.DrawRectangle(pen,Brush(color),x,y,w,h);
        svg.Append($"<rect x='{F(x)}' y='{F(y)}' width='{F(w)}' height='{F(h)}' rx='{F(r)}' fill='{color}' stroke='{border??"none"}'>{Tip(tip)}</rect>");
    }
    static string Tip(string tip)=>tip==null?"":$"<title>{E(tip)}</title>";
    void Path(XPoint[] pts,string color,double thickness,string tip=null){
        if(pts.Length<2)return;
        g.DrawLines(new XPen(C(color),thickness),pts);
        svg.Append($"<polyline points='{string.Join(" ",pts.Select(p=>F(p.X)+","+F(p.Y)))}' stroke='{color}' stroke-width='{F(thickness)}' fill='none'>{Tip(tip)}</polyline>");
    }
    void Line(double x,double y,double a,double b,string col=Border,double width=1)=>Path([new(x,y),new(a,b)],col,width);
    void Dot(double x,double y,double r,string color,string tip=null){
        g.DrawEllipse(Brush(color),x-r,y-r,r*2,r*2);
        svg.Append($"<circle cx='{F(x)}' cy='{F(y)}' r='{F(r)}' fill='{color}'>{Tip(tip)}</circle>");
    }
    void Arc(double x,double y,double radius,double start,double fraction,string color,double stroke,string tip=null){
        if(fraction<=0)return;
        int n=Math.Max(2,(int)Math.Ceiling(fraction*180));
        Path(Enumerable.Range(0,n+1).Select(i=>{
            double angle=(start+fraction*i/n)*Math.Tau;
            return new XPoint(x+radius*Math.Sin(angle),y-radius*Math.Cos(angle));
        }).ToArray(),color,stroke,tip);
    }
    void Card(double x,double y,double w,double h,string title=null){
        Box(x,y,w,h,White,13,Border);
        if(title!=null)T(x+17,y+13,title,16,Navy,true,w-34);
    }
    void Bar(double x,double y,double width,double? fraction,string color,double height=9,string tip=null){
        Box(x,y,width,height,"#E8EFF6",5);
        if(fraction.HasValue)Box(x,y,width*Math.Clamp(fraction.Value,0,1),height,color,5,null,tip);
    }
    void Page(string title,string section){
        g?.Dispose();var p=doc.AddPage();p.Size=PdfSharp.PageSize.A4;
        g=XGraphics.FromPdfPage(p);g.ScaleTransform(p.Width.Point/794,p.Height.Point/1123);
        sheets.Add(new($"<section class='sheet' aria-label='{E(title)}'><svg viewBox='0 0 794 1123' xmlns='http://www.w3.org/2000/svg' role='img' aria-label='{E(title)}'>"));
        Box(0,0,794,1123,White,0);Box(0,0,794,107,Navy,0);
        for(int i=0;i<3;i++)Box(35+i*7,34-i*5,5,7+i*5,"#55D8D1",1);
        T(66,21,"SYSTEM DIAGNOSTICS",15,White,true);End(758,22,"IT INFRASTRUCTURE   /   "+section,12,"#BFD6EB",true);
        T(34,52,title,28,White,true,530);End(758,59,s.Computer,16,White,true,180);
        T(36,120,$"{s.Type} scan    /    {s.Started:dd MMM yyyy   HH:mm:ss}",13,Sub,true,390);
        End(758,120,$"Generated {generated:dd MMM yyyy   HH:mm:ss zzz}",12,Sub);
        Line(36,1076,758,1076);
        T(36,1088,$"System Diagnostics    /    System Diagnostics    /    {s.Id.ToString("N")[..10].ToUpperInvariant()}",12,Sub);
        End(758,1088,$"PAGE  {sheets.Count:00}",12,Navy,true);
    }
    Dashboard(Scan scan,IEnumerable<Scan> previous){
        s=scan;history=previous?.Where(a=>a.Id!=s.Id&&a.Computer==s.Computer&&a.Started<s.Started).OrderBy(a=>a.Started).ToList()??[];
        doc.Info.Title="System Diagnostics | System Health and Diagnostic Report";doc.Info.Author="System Diagnostics";
    }
    public static byte[] Build(Scan scan,string format,IEnumerable<Scan> previous=null){
        using var d=new Dashboard(scan.Reviewed(),previous);
        if(format!="technical")d.Assessment();
        if(format!="executive")d.Executive();
        if(format=="technical")d.Technical();
        else if(format!="executive"){d.Issues();d.Purchases();d.Actions();
            d.Performance();d.Storage();d.Windows();d.HistoryPage();
            d.ComponentTable();d.Finish();}
        d.g.Dispose();d.g=null;
        if(format=="html")return Encoding.UTF8.GetBytes(d.Interactive());
        using var stream=new MemoryStream();d.doc.Save(stream,false);return stream.ToArray();
    }
    public void Dispose(){g?.Dispose();doc.Dispose();}
}
