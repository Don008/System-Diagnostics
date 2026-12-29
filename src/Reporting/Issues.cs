sealed partial class Dashboard
{
    static string Part(Finding r,string name)=>Analysis.Detail(r).Split('\n').FirstOrDefault(l=>l.StartsWith(name+"   "))?.Substring(name.Length+3)??NA;
    void Issues(){
        int y=0;
        void Next(){Page("What is wrong with this machine?","03   FINDINGS");y=155;}
        Next();
        var groups=Decisions.Where(r=>Diagnosis.Priority(r)<5&&!Analysis.Gap(r))
            .OrderBy(Diagnosis.Priority)
            .GroupBy(r=>(r.Component,r.Severity,r.Source,r.Cause,r.Action,r.Expected,Key:r.Component=="Events"?string.Join(" • ",r.Issue.Split(" • ").Take(2)):r.Issue));
        foreach(var group in groups.OrderBy(g=>g.Min(Diagnosis.Priority)).ThenByDescending(g=>g.Sum(a=>a.Issue.Length))){
            var r=group.MinBy(Diagnosis.Priority);var color=Color(r.Severity);
            var pairs=new List<(string name,string text)>();
            void Add(string key,string value){
                foreach(var l in Wrap(value,536,13)){pairs.Add((key,l));key="";}
            }
            var title=group.Key.Key;
            string affected=r.Component=="Events"?title.Split(" • ")[0].Replace("Microsoft-Windows-",""):r.Component;
            Add("Problem",title);Add("Interpretation",r.Component=="Events"?"Observed historical record. Current impact and root cause require verification.":"Observed condition. Verify any proposed cause.");
            if(r.Component=="Events"){
                Add("Measured",$"{group.Sum(CountOf)} retrieved records across {group.Count()} {(group.Count()==1?"signature":"signatures")}. {r.Source}");
                foreach(var a in group){
                    var fields=a.Issue.Split(" • ");
                    Add("Evidence",string.Join(" • ",fields.Skip(2))+"   /   "+CountOf(a)+(CountOf(a)==1?" hit":" hits")+"   /   "+a.Value.Split(" • ").Last());
                }
            }else{
                Add("Measured",r.Value);Add("Evidence",r.Source+"   /   "+r.Time.ToString("g"));
            }
            Add("Expected",r.Expected);Add("Probable cause",Part(r,"Probable cause"));Add("Impact if ignored",Procedure.For(r).Impact);Add("Operation",Procedure.Operation(r));Add("Verification",Procedure.For(r).Verify);
            Add("Action",Part(r,"Troubleshooting"));Add("Replacement",Diagnosis.Replacement(r));Add("Upgrade",Diagnosis.Upgrade(r));Add("Confidence",Part(r,"Confidence"));
            int offset=0;
            while(offset<pairs.Count){
                int take=Math.Min(47,pairs.Count-offset);int height=59+take*16;
                if(y+height>1063)Next();
                if(pairs.Count-offset-take is >0 and <6){take-=6;height-=96;}
                Card(36,y,722,height);Box(36,y,5,height,color,3);
                Dot(66,y+24,11,color);Mid(66,y+14,Analysis.Alert(r)?"!":"i",15,White,true);
                T(86,y+14,r.Severity+"    /    "+affected+(offset==0?"":"   /   continued"),15,color,true,420);
                End(738,y+15,"P"+Diagnosis.Priority(r),13,color,true);
                int top=y+46;
                foreach(var (name,value) in pairs.Skip(offset).Take(take)){T(55,top,name,12,Sub,true);T(190,top,value,13,Text,false,546);top+=16;}
                y+=height+12;offset+=take;
            }
        }
        if(y==155){
            Card(36,155,722,144,"No active issue identified in the available evidence");
            T(55,212,"Review coverage before relying on this result. Missing tests can conceal a fault.",14,Sub);
            T(55,250,"Assessed checks   /   "+Scoring.Ratio(s),15,Navy,true);
        }
    }
}
