sealed partial class Dashboard
{
    void Technical(){
        int y=1100;
        var integrity=s.Rows.Where(r=>r.Source.StartsWith("Integrity")).ToArray();
        bool moved=false;
        foreach(var r in s.Rows.OrderBy(r=>r.Severity=="CRITICAL"?0:r.Severity=="WARNING"?1:2).ThenBy(r=>r.Component)){
            if(!moved&&r.Source.StartsWith("Integrity")){
                moved=true;
                if(y+integrity.Length*145>1060)y=1100;
            }
            var title=Wrap(r.Severity+"   /   "+r.Component+"   /   "+r.Issue,670,13,true);
            var content=Wrap(r.Value+"\n"+r.Source+"    •    "+r.Time.ToString("g")+"    •    "+r.Confidence,670,12);
            if(Analysis.Relevant(r))content.AddRange(Wrap("Expected   "+r.Expected+"\nCause   "+r.Cause+"\nAction   "+r.Action,670,12));
            var lines=title.Concat(content).ToArray();int offset=0;
            while(offset<lines.Length){
                if(y+Math.Min(8,lines.Length-offset)*16+34>1060||lines.Length<20&&offset==0&&y+lines.Length*16+34>1060){
                    Page("Technical diagnostic record","07   EVIDENCE");y=155;
                }
                int n=Math.Min((1060-y-32)/16,lines.Length-offset);
                Card(36,y,722,30+n*16);
                for(int i=0;i<n;i++){
                    var head=offset+i<title.Count;
                    T(54,y+13+i*16,lines[offset+i],head?13:12,head?Color(r.Severity):Text,head,679);
                }
                y+=42+n*16;offset+=n;
            }
        }
        if(y<620 && s.Rows.Count>0){
            Card(36,y,722,175,"Evidence notes");
            T(54,y+52,"A skipped integrity command provides no evidence about system file corruption.",14,Text,false,673);
            T(54,y+83,"An unavailable sensor cannot confirm safe operating conditions.",14,Text,false,673);
            T(54,y+114,"Use the JSON export for the original measurements, record timestamps and identifiers.",14,Text,false,673);
        }    }
}
