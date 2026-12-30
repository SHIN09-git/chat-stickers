using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;

namespace ChatStickers;
internal static class Program {
    [STAThread]
    static int Main(string[] args){
        string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ChatStickers");
        string assets=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","assets"));
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
#if DEBUG
        if(args.Length==3&&args[0]=="--manage")return Test.Manage(app,args[1],args[2]);
        if(args.Length==3&&args[0]=="--order")return Test.Order(app,args[1],args[2]);
        if(args.Length==4&&args[0]=="--perf")return Test.Perf(app,args[1],args[2],int.Parse(args[3]));
        if(args.Length>=3 && args[0]=="--sources")return Test.Sources(app,args[1],args[2],Array.Exists(args,x=>x=="--count-local"));
        if(args.Length>=3 && args[0]=="--smile")return Test.Launcher(app,args[1],args[2]);
        if(args.Length>=3 && args[0]=="--motion")return Test.Media(app,args[1],args[2],Array.Exists(args,x=>x=="--offline"));
        if(args.Length>=3 && args[0]=="--tags")return Test.Tags(app,args[1],args[2]);
        if(args.Length>=3 && args[0]=="--interactive")return Test.Interactive(app,args[1],args[2]);
        if(args.Length>=3 && args[0]=="--test")return Test.Run(app,args[1],args[2]);
#endif
        Directory.CreateDirectory(home);
        using var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ChatStickers.Open",out bool first);
        if(!first){
            if(!Array.Exists(args,x=>x=="--tray"))show.Set();
            return 0;
        }
        try{
            var location=new LibraryLocation(home);
            Library library;
            try{library=location.Open(assets);}
            catch(Exception)when(location.Custom){
                if(MessageBox.Show("无法打开自定义图库。请连接原磁盘后重试，或切回默认图库。\n切回会使用默认图库原有的内容和设置，两边文件都会保留。\n\n现在切回默认图库吗？",
                    "表情库",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 1;
                library=location.Restore(assets);
            }
            var picker=new Picker(library,location:location);
            var registration=ThreadPool.RegisterWaitForSingleObject(show,(_,_)=>app.Dispatcher.InvokeAsync(()=>picker.Open(false)),null,-1,false);
            if(!Array.Exists(args,x=>x=="--tray"))picker.Open(false);
            File.WriteAllText(Path.Combine(home,"session.txt"),Environment.ProcessId+"\n"+(picker.LaunchEnabled?"表情按钮":"托盘入口"));
            int rc=app.Run();
            registration.Unregister(null);
            return rc;
        }catch(Exception ex){
            File.WriteAllText(Path.Combine(home,"error.txt"),ex.ToString());
            MessageBox.Show("无法打开表情库。"+ex.Message,"表情库",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }
}
