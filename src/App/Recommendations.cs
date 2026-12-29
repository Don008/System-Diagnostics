public partial class Shell
{
    void Recommendations(){
        var result=scan.Reviewed();
        if(result.Rows.Count==0){page.Children.Add(Label("Run or load a scan to review recommendations."));page.Children.Add(Btn("Run Quick Scan",()=>Start("Quick")));return;}
        page.Children.Add(Label(Diagnosis.Summary(result)));
        var filter=new ComboBox{ItemsSource=Diagnosis.Filters,SelectedIndex=0,Margin=new(6)};
        var list=new ListBox{Height=215,Margin=new(6)};
        var output=Label("");
        var actions=new WrapPanel();
        var rows=Diagnosis.Review(result).ToArray();
        Finding[] shown=[];
        void Refresh(){
            shown=rows.Where(r=>Diagnosis.Matches(r,filter.SelectedIndex)).ToArray();
            list.ItemsSource=shown.Select(r=>$"P{Diagnosis.Priority(r)}   {r.Component}   /   {r.Issue}").ToArray();
            list.SelectedIndex=shown.Length>0?0:-1;
            if(shown.Length==0)output.Text="No matching evidence.";
        }
        void Use(Action<Finding> run){
            if(list.SelectedIndex<0){output.Text="Select a finding first.";return;}
            try{run(shown[list.SelectedIndex]);}catch(Exception e){Engine.Log(e);output.Text="Operation unavailable • "+e.Message;}
        }
        filter.SelectionChanged+=(_,_)=>Refresh();
        list.SelectionChanged+=(_,_)=>Use(r=>output.Text=Analysis.Detail(r));
        void Add(string label,Action<Finding> run)=>actions.Children.Add(Btn(label,()=>Use(run)));
        Add("View Problem",r=>output.Text=Procedure.Detail(r));
        Add("View Solution",r=>output.Text=Procedure.For(r).Steps(r));
        Add("Copy Diagnostic Command",r=>{Clipboard.SetText(Procedure.For(r).Command);output.Text="Copied for review only • "+Procedure.For(r).Command;});
        Add("View Evidence",r=>output.Text=$"{r.Time:g}   {r.Issue}\n{r.Evidence}\nExpected • {r.Expected}");
        Add("Recheck Component",r=>{
            if(result.Computer!=Environment.MachineName){output.Text="Run on the original machine.";return;}
            if(r.Source.StartsWith("Integrity")||r.Source=="Workload"){ShowPage(r.Source=="Workload"?"Performance Monitor":"Full Scan");return;}
            if(MessageBox.Show($"Refresh {r.Component} using a new read-only {(result.Type=="Full"?"Full":"Quick")} scan? Optional integrity checks are excluded.","Recheck",MessageBoxButton.YesNo)==MessageBoxResult.Yes)Start(result.Type=="Full"?"Full":"Quick",true);
        });
        Add("Export Action Plan",r=>{
            var dialog=new Microsoft.Win32.SaveFileDialog{FileName="Diagnostics-actions-"+result.Started.ToString("yyyyMMdd-HHmmss")+".txt",Filter="Text|*.txt"};
            if(dialog.ShowDialog()!=true)return;
            using var writer=new StreamWriter(dialog.FileName,false,Encoding.UTF8);
            writer.WriteLine(Diagnosis.Summary(result));
            foreach(var item in shown)writer.WriteLine("\n"+Procedure.Detail(item));
            output.Text="Saved filtered actions • "+dialog.FileName;
        });
        Add("Compare Before and After",r=>{
            var prior=History.Query().Where(x=>x.Computer==result.Computer&&x.Type==result.Type&&x.Started<result.Started).MaxBy(x=>x.Started)?.Reviewed();
            if(prior==null){output.Text="No earlier same-machine scan of this type. Use Scan History for manual comparisons.";return;}
            var old=prior.Rows.FirstOrDefault(x=>x.Component==r.Component&&x.Issue==r.Issue&&x.Source==r.Source);
            output.Text=$"Before {prior.Started:g} • {old?.Severity} {old?.Value??"No matching evidence"}\nAfter {result.Started:g} • {r.Severity} {r.Value}\n"+string.Join("\n",Comparison.Trends(prior,result).Concat(History.Compare(prior,result)).Take(30));
        });
        page.Children.Add(filter);page.Children.Add(list);page.Children.Add(actions);page.Children.Add(output);Refresh();
    }
}
