#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ChatStickers;
internal static partial class Test {
    public static int Media(Application app,string assets,string output,bool offline){
        string home=Directory.CreateDirectory(Path.Combine(output,"motion-fixture")).FullName;
        var log=Path.Combine(output,"motion.txt"); File.WriteAllText(log,"");
        void Log(string m)=>File.AppendAllText(log,m+Environment.NewLine);
        int result=1;
        app.Dispatcher.InvokeAsync(async ()=>{
            try {
                var lib=new Library(assets,home){AllowReplies=!offline};
                var gif=Path.Combine(assets,"pack","hop.gif");
                var webp=Path.Combine(assets,"pack","kiss.webp");
                var still=Path.Combine(assets,"static.webp");
                var broken=Path.Combine(home,"invalid.gif");
                File.WriteAllText(broken,"bad image");
                var all=new[]{gif,webp,still};
                foreach(var file in all){
                    using var motion=new Motion(file);
                    var name=Path.GetFileNameWithoutExtension(file);
                    Log(name+" count="+motion.Count);
                    if(motion.Animated){
                        var frames=Motion.Preview(file,CancellationToken.None);
                        Log(name+" duration="+frames.Sum(x=>x.Milliseconds));
                        Check(frames.Count>=25 && frames.Sum(x=>x.Milliseconds)==1800,"timing");
                        Motion.SavePng(motion.ContactSheet(),Path.Combine(output,name+"-frames.png"));
                    }
                }
                var picker=new Picker(lib);
                picker.Open(false);
                await Task.Delay(120);
                Shot(picker,Path.Combine(output,"motion-all.png"));
                await picker.ImportAsync(new[]{gif,webp,still,webp,broken});
                Log("start "+picker.Status.Text);
                await Task.Delay(150);
                Shot(picker,Path.Combine(output,"motion-import.png"));
                Check(lib.Filter("我的","").Count()==3,"mixed import");
                Check(lib.Filter("我的","动图").Count()==2,"2 animations");
                var first=lib.Filter("我的","GIF").Single();
                Check(lib.Filter("我的","webp").Count()==2,"both webp");
                foreach(var card in lib.Filter("我的","")){
                    var original=all.Single(p=>Path.GetFileNameWithoutExtension(p)==card.Title);
                    Check(File.ReadAllBytes(original).SequenceEqual(File.ReadAllBytes(card.FileName)),"changed original");
                    if(card.Animated){
                        var data=Desktop.FilePayload(card.FileName);
                        Check(data.GetFileDropList().Cast<string>().Single()==card.FileName && !data.ContainsImage(),"file clipboard payload");
                    }
                }
                Log("original files, mixed, invalid, duplicate, static/animated, file payload OK");
                var playing=picker.Play(first);
                await Task.Delay(240);
                var a=first.Display;
                Shot(picker,Path.Combine(output,"motion-play-a.png"));
                await Task.Delay(350);
                var b=first.Display;
                Shot(picker,Path.Combine(output,"motion-play-b.png"));
                Check(!ReferenceEquals(a,b),"animated preview");
                picker.Hide();await playing;
                Check(ReferenceEquals(first.Display,first.Image),"playback stopped");
                Log("preview played, stopped on hide");
                if(offline){
                    Check(!picker.recognition.Active&&picker.recognition.Remaining==0,"unexpected recognition");
                    Log("PASS (offline, no model request)");result=0;return;
                }
                await picker.recognition.Completion;
                var updated=new Library(assets,home);
                foreach(var item in updated.Filter("我的",""))Log(item.Title+" "+item.Info?.SearchText);
                Check(updated.All.Count(c=>c.Info!=null)==3,"recognition failed: "+picker.recognition.Error);
                Log("PASS");result=0;
            }catch(Exception e){Log(e.ToString());}
            finally{app.Shutdown();}
        });
        app.Run();return result;
    }
}
#endif
