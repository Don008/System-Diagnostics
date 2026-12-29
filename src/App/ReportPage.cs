public partial class Shell
{
    void ReportPage(){
        string[] formats=["executive","pdf","html","technical","csv","json"];
        page.Children.Add(Label(scan.Rows.Count==0?"Run or load a scan first.":scan.Summary,17));
        page.Children.Add(Label("Select the report format",14));
        var choice=new ComboBox{ItemsSource=new[]{"Executive Summary PDF • 1 page","Detailed Graphical PDF","Interactive HTML Dashboard","Technical Diagnostic Report • PDF","Excel-compatible CSV","JSON"},SelectedIndex=1,Padding=new(10),Margin=new(5)};
        page.Children.Add(choice);
        Field("Export directory",folder,v=>folder=v);
        page.Children.Add(Label("Preview opens a local copy in your default viewer. Temporary previews are saved under your Diagnostics profile."));
        async void Generate(bool preview){
            if(scan.Rows.Count==0){status.Text="Run or load a scan first.";return;}
            if(active!=null){status.Text="Wait for the current operation to finish.";return;}
            var selectedScan=scan;selectedScan.Technician=tech;
            var fmt=formats[choice.SelectedIndex];
            string location=preview?Path.Combine(Engine.Home,"Previews"):folder;
            status.Text="Preparing report…";
            try{
                var file=await Task.Run(()=>Report.Save(selectedScan,location,fmt));
                status.Text=file;
                if(preview){
                    if(fmt is "json" or "csv"){
                        var text=new TextBox{Text=File.ReadAllText(file),IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
                        new Window{Title="Report Preview",Content=text,Owner=this,Width=900,Height=650}.Show();
                    }else Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
                }
            }catch(Exception e){Engine.Log(e);status.Text="Report unavailable";MessageBox.Show(e.Message);}
        }
        page.Children.Add(Btn("Report Preview",()=>Generate(true)));
        page.Children.Add(Btn("Export selected report",()=>Generate(false)));
    }
}
