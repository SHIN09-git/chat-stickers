#if DEBUG
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChatStickers;
internal static partial class Test {
    static void Check(bool ok,string detail){if(!ok)throw new Exception(detail);}
    [DllImport("user32.dll")] static extern int CountClipboardFormats();
    static void Shot(Window w,string file){
        w.UpdateLayout();
        var dpi=VisualTreeHelper.GetDpi(w);
        var b=new RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth*dpi.DpiScaleX),(int)Math.Ceiling(w.ActualHeight*dpi.DpiScaleY),
               dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
        b.Render(w);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(b));
        using var fs=File.Create(file);encoder.Save(fs);
    }
    public static int Interactive(Application app,string assets,string outDir){
        var log=Path.Combine(outDir,"interactive.txt");
        var lib=new Library(assets,Path.Combine(outDir,"sandbox-interactive"));
        var w=new Picker(lib);
        var test=new RichTextBox();
        System.Windows.Automation.AutomationProperties.SetAutomationId(test,"ChatStickers.Composer");
        var host=new Window{Title="表情库 · 本机输入测试",Width=510,Height=360,Content=test};
        host.Closed+=(_,_)=>app.Shutdown();
        w.IsVisibleChanged+=(_,_)=>File.AppendAllText(log,"\nvisible="+w.IsVisible+"  hint="+w.Status.Text);
        app.Dispatcher.InvokeAsync(async ()=>{
            File.WriteAllText(log,"launcher "+w.LaunchEnabled);
            host.Show();test.Focus();Desktop.TestTarget=new WindowInteropHelper(host).Handle;
            for(int i=0;i<720;i++){
                await Task.Delay(150);
                if(test.Document.Blocks.Count==0)continue;
                for(var p=test.Document.ContentStart;p!=null;p=p.GetNextContextPosition(System.Windows.Documents.LogicalDirection.Forward)){
                    if(p.GetAdjacentElement(System.Windows.Documents.LogicalDirection.Forward) is Image img){
                        await Task.Delay(300);Shot(host,Path.Combine(outDir,"interactive.png"));
                        File.AppendAllText(log,"\npasted image: "+img.Source.Width+"x"+img.Source.Height+" · recent "+lib.Recent.FirstOrDefault());
                        await Task.Delay(3500);app.Shutdown();return;
                    }
                }
            }
            app.Shutdown();
        });
        return app.Run();
    }
    public static int Run(Application app,string assets,string outDir){
        int exit=1;Directory.CreateDirectory(outDir);
        var report=Path.Combine(outDir,"check.txt");File.WriteAllText(report,"");
        void Log(string message)=>File.AppendAllText(report,message+"\n");
        app.Dispatcher.InvokeAsync(async ()=>{
          try{
            var home=Path.Combine(outDir,"sandbox-"+Guid.NewGuid().ToString("N")[..6]);
            var lib=new Library(assets,home);
            var w=new Picker(lib);
            var handle=new WindowInteropHelper(w).Handle;
            Log("launcher: "+w.LaunchEnabled);
            Check(w.LaunchEnabled,"no launcher");
            var codex=Process.GetProcessesByName("ChatGPT").FirstOrDefault(p=>p.MainWindowHandle!=IntPtr.Zero);
            Log("Codex window guard: "+(codex!=null&&Desktop.IsCodex(codex.MainWindowHandle)));
            Check(!Desktop.IsCodex(handle),"picker is not a paste target");
            w.Open(false);
            await Task.Delay(260);
            Check(w.IsVisible,"open failed");
            Log("DPI: "+VisualTreeHelper.GetDpi(w).PixelsPerInchX);
            Shot(w,Path.Combine(outDir,"picker.png"));
            if(!File.Exists(Path.Combine(assets,"catalog.json"))){
                Check(w.Cards.Items.Count==0 && w.Empty.IsVisible && w.EmptyNote.Text.Contains("导入"),"empty library");
                Check(w.Categories.Children.Count==2 && !w.SortButton.IsVisible,"only usable tabs");
                Check(!w.recognition.Active && w.recognition.Remaining==0,"unexpected initial work");
                w.AutoTags.IsChecked=false;
                w.AutoTags.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Check(!lib.Automatic,"local-only setting");
                var input=Path.Combine(assets,"sticker.png");
                await w.ImportInputs(new[]{StickerInput.File(input),StickerInput.File(input)},false);
                await Task.Delay(120);
                Check(w.Cards.Items.Count==1 && !w.Empty.IsVisible && w.SortButton.IsVisible,"first import");
                Shot(w,Path.Combine(outDir,"first-import.png"));
                w.Search.Text="sticker";
                Check(w.Cards.Items.Count==1,"search import");
                var item=(Card)w.Cards.Items[0];
                lib.Save(item.Id);
                var fresh=new Library(assets,home);
                Check(fresh.Filter("最近","").Single().Id==item.Id && fresh.Builtins.Count==0,"persist import");
                w.Hide();Log("PASS: empty start, first import, duplicate, search, persistence, recent");
                exit=0;return;
            }
            Check(w.Cards.Items.Count==26,"wrong number of cards");
            w.Search.Text="心虚";await Task.Delay(80);
            Check(w.Cards.Items.Count==1 && ((Card)w.Cards.Items[0]).Id=="oops","failed to search");
            Shot(w,Path.Combine(outDir,"search.png"));
            w.Search.Clear();
            foreach(RadioButton b in w.Categories.Children)if((string)b.Content=="斗图")b.IsChecked=true;
            await Task.Delay(80);Check(w.Cards.Items.Count==8,"filter");
            Shot(w,Path.Combine(outDir,"battle.png"));
            w.Hide();Log("display/search/filter OK");
            var file=lib.Builtins.First(c=>c.Id=="ready").FileName;
            var res=lib.Import(new[]{file,file,Path.Combine(assets,"catalog.json")});
            Check(res==(1,1,1),"import failed: "+res);
            lib.Save("ready");lib.Save("watch");lib.Save("ready");
            var reload=new Library(assets,home);
            Check(reload.Filter("我的","").Count()==1 && reload.Filter("最近","").Select(c=>c.Id).SequenceEqual(new[]{"ready","watch"}),"history");
            Log("import duplicate/invalid, recent unique order and persistence OK");
            Check(!await Desktop.TryPaste(handle,0),"foreground guard");
            var formats=Clipboard.GetDataObject()?.GetFormats(false);
            if(CountClipboardFormats()>1 || formats is {Length:>0}) {
                Log("Clipboard in use. Skipped clipboard test.");exit=0;return;
            }
            uint seq=0;
            try {
              seq=await Desktop.Copy(Library.Read(file,0));
              Log("clipboard formats "+string.Join(",",Clipboard.GetDataObject()?.GetFormats(false)??Array.Empty<string>()));
              Check(Clipboard.ContainsImage() && Clipboard.ContainsData("PNG"),"clipboard image formats");
              using var png=Clipboard.GetData("PNG") as MemoryStream;
              Check(png!=null && png.Length>32,"no PNG image");
              png!.Position=0;
              var decoded=new PngBitmapDecoder(png,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
              byte[] corner=new byte[4];decoded.CopyPixels(new Int32Rect(0,0,1,1),corner,4,0);
              Check(corner[3]==0 && decoded.PixelWidth==240,"PNG alpha failure");
              Log("PNG transparency OK");
              var back=Clipboard.GetImage();
              Check(back is {PixelWidth:240,PixelHeight:212},"clipboard image missing or wrong dimensions");
              var pane=new RichTextBox();
              System.Windows.Automation.AutomationProperties.SetAutomationId(pane,"ChatStickers.Composer");
              var host=new Window {Title="表情库 · 粘贴测试", Width=420,Height=292,ShowInTaskbar=false,Content=pane};
              host.Show();host.Activate();pane.Focus();Desktop.SetForegroundWindow(new WindowInteropHelper(host).Handle);await Task.Delay(160);
              Log("RichTextBox can paste: "+System.Windows.Input.ApplicationCommands.Paste.CanExecute(null,pane));
              Check(Desktop.NativeSize==(Environment.Is64BitProcess?40:28),"bad Win32 INPUT size");
              Desktop.TestTarget=new WindowInteropHelper(host).Handle;
              if(Desktop.GetForegroundWindow()==Desktop.TestTarget){
                  Check(await Desktop.TryPaste(Desktop.TestTarget,seq),"Ctrl+V");
                  Log("Ctrl+V dispatched to our own test input");
              }else{
                  Log("No test window focus, testing rich text paste only");
                  pane.Paste();
              }
              await Task.Delay(250); Shot(host,Path.Combine(outDir,"paste.png"));host.Hide();
              Log("paste returned, "+pane.Document.Blocks.Count+" blocks");
              var images=0;
              for(var pos=pane.Document.ContentStart;pos!=null;pos=pos.GetNextContextPosition(System.Windows.Documents.LogicalDirection.Forward)){
                  if(pos.GetPointerContext(System.Windows.Documents.LogicalDirection.Forward)==System.Windows.Documents.TextPointerContext.EmbeddedElement &&
                     pos.GetAdjacentElement(System.Windows.Documents.LogicalDirection.Forward) is Image)images++;
              }
              Log("inserted images: "+images);Check(images==1,"rich text paste");
              Log("clipboard PNG, bitmap and RichTextBox paste verified 240x212");
            }finally{
              if(seq!=0 && seq==Desktop.GetClipboardSequenceNumber()){
                Clipboard.Clear();Log("cleared temporary image");
              }

            }
            exit=0;Log("passed");
          }catch(Exception ex){ Log(ex.ToString()); }
          finally{app.Shutdown();}
        });
        app.Run();return exit;
    }
}
#endif
