sealed partial class Dashboard
{
    void ComponentTable(bool actions=false){
        int y=1100;
        int[] left=[47,196,382,563],width=[138,175,170,181];
        void Header(){
            Page(actions?"Prioritized action plan":"Component assessment",actions?"06   PRIORITIES":"10   EVIDENCE");
            Box(36,155,722,54,Navy,7);
            string[] names=["Component","Measured / expected","Problem / possible cause","Action / replacement"];
            string[] second=["Condition / priority","Diagnostic source","Confidence","Upgrade decision"];
            if(actions){names=["Priority / component","Problem","Recommended action","Expected benefit"];second=["Finding count","Grouped by solution","Inspection window","Verification"];}
            for(int i=0;i<4;i++){T(left[i],164,names[i],12,White,true);T(left[i],183,second[i],11,White);}
            y=212;
        }
        void RowCells(string color,params string[] cells){
            if(y>1010)Header();
            var columns=cells.Select((v,i)=>Wrap(v,width[i],12)).ToArray();
            int count=columns.Max(a=>a.Count);
            for(int offset=0;offset<count;offset+=52){
                int h=20+15*Math.Min(count-offset,52);
                if(y+h>1057)Header();
                Box(36,y,722,h,Tint,4);Box(36,y,4,h,color,2);
                for(int i=0;i<4;i++){
                    int pos=y+8;
                    foreach(var line in columns[i].Skip(offset).Take(52)){
                        T(left[i],pos,line,12,i==0?color:Text,i==0,width[i]);pos+=15;
                    }
                }
                y+=h+4;
            }
        }
        if(actions){
            foreach(var group in ActionGroups()){
                var r=group.First();var p=group.Key.Procedure;
                RowCells(Color(r.Severity),"P"+group.Key.Priority+" • "+r.Component+"\n"+group.Count()+" findings",
                    string.Join("\n",group.Select(ShortIssue).Distinct()),group.Key.Action+"\n"+p.Window,p.Benefit(r)+"\n"+p.Verify);
            }
            return;
        }
        foreach(var r in Decisions.Where(r=>r.Component!="Events").Concat(s.Rows.Where(r=>r.Component=="Events"&&r.Issue.StartsWith("Application Error")))){
            var priority=Diagnosis.Priority(r);
            var known=priority==5;
            var gap=Analysis.Gap(r);
            string problem=r.Issue;
            string certainty=gap?"Unknown":known?"Observed only":r.Component=="Events"?"Event confirmed, cause unresolved":r.Confidence;
            RowCells(Color(r.Severity),r.Component+"\n"+r.Severity+" • P"+priority,r.Value+"\nTarget • "+r.Expected+"\n"+r.Source,
                problem+"\n"+(known||r.Cause=="N/A"?"":r.Cause+"\n")+certainty,
                (known?"Retain baseline":Diagnosis.Next(r))+"\n"+Diagnosis.Replacement(r)+"\n"+Diagnosis.Upgrade(r));
        }
        foreach(var group in Inventory().GroupBy(t=>(t.Item1,t.Item2))){
            var (label,color)=group.Key;
            foreach(var batch in group.Chunk(5)){
                var body=string.Join("\n",batch.GroupBy(t=>t.Item3).Select(g=>g.Count()>1?$"{g.Count()} entries • {g.Key}":g.Key));
            
            
                RowCells(color,label,body,"Inventory evidence only.\nNo independent diagnosis.","Confirm intended configuration. No purchase decision from inventory alone.");
            }
        }
    }
}
