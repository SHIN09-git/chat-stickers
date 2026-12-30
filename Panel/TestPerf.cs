#if DEBUG
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ChatStickers;
internal static partial class Test {
    static T? Descendant<T>(DependencyObject node) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
            var child=VisualTreeHelper.GetChild(node,i);
            if(child is T t)return t;
            if(Descendant<T>(child) is T match)return match;
        }
        return null;
    }
    static Dictionary<string,double> Metrics=new();
    static void Sample(string name,Action body,int repeats=9){
        body();
        var times=new List<double>();var bytes=new List<long>();
        for(int i=0;i<repeats;i++){
            var a=GC.GetAllocatedBytesForCurrentThread();
            var start=Stopwatch.GetTimestamp();
            body();
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            bytes.Add(GC.GetAllocatedBytesForCurrentThread()-a);
        }
        Metrics[name+"_ms"]=Math.Round(times.Order().ElementAt(repeats/2),5);
        Metrics[name+"_bytes"]=bytes.Order().ElementAt(repeats/2);
    }
    // Synchronous layout, not GPU presentation latency. WPF uses its own native heap too.
    public static int Perf(Application app,string assets,string folder,int size){
        var home=Directory.CreateDirectory(Path.Combine(folder,"fixture-"+size)).FullName;
        var report=Path.Combine(folder,"perf-"+size+".json");
        var exit=1;
        app.Dispatcher.InvokeAsync(async ()=>{
            try{
                var seed=new Library(assets,home);
                var stills=seed.Builtins.Where(x=>!x.Animated).ToArray();
                for(int i=0;i<size;i++){
                    var card=stills[i%stills.Length];
                    var key=i.ToString("x16");
                    var name=Path.Combine(seed.UserFiles,$"QQ 表情 {i}--{key}.png");
                    if(File.Exists(name))continue;
                    File.Copy(card.FileName,name);
                    seed.Store.Put("u-"+key,new Caption(card.Title,"拿这张表情回应朋友的"+card.Title,
                        new[]{i%2==0?"开心":"调侃","轻松"},new[]{"和朋友斗图","聊天接梗"},card.Tags.Split(' ')));
                }
                var lib=new Library(assets,home){AllowReplies=false};
                var picker=new Picker(lib,new Recognition(lib,(_,_)=>throw new Exception("offline"))){
                    Bench=true,ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,
                    Topmost=false,Left=-25000,Top=-25000};
                picker.Launcher.Stop();
                Metrics["count"]=lib.All.Count;
                var watch=Stopwatch.StartNew();
                picker.Open(false);picker.UpdateLayout();
                Metrics["firstLayout_ms"]=watch.Elapsed.TotalMilliseconds;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                int realized=0;long pixels=0;
                for(int i=0;i<picker.Cards.Items.Count;i++){
                    if(picker.Cards.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem item)continue;
                    var bitmap=Descendant<Image>(item)?.Source as BitmapSource;
                    if(bitmap!=null){realized++;pixels+=(long)bitmap.PixelWidth*bitmap.PixelHeight;}
                }
                Metrics["realized"]=realized;Metrics["bound_pixels"]=pixels;
                using var process=Process.GetCurrentProcess();
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();process.Refresh();
                Metrics["private_MiB"]=Math.Round(process.PrivateMemorySize64/1048576.0,2);
                Metrics["working_MiB"]=Math.Round(process.WorkingSet64/1048576.0,2);
                Sample("reopen",()=>{picker.Hide();picker.Open(false);picker.UpdateLayout();});
                Check(picker.Cards.Items.Count==size+26,"incomplete grid");
                // Check the known literal subsets separately, since synonyms may add more results.
                var expected=new int[2];
                for(int parity=0;parity<2;parity++){
                    var matches=lib.Filter("我的",parity==0?"开心 轻松":"调侃 轻松").Select(c=>c.Id).ToHashSet();
                    for(int i=parity;i<size;i+=2)Check(matches.Contains("u-"+i.ToString("x16")),"lost literal search hit");
                    expected[parity]=matches.Count;
                }
                Sample("filter_100",()=>{
                    for(int i=0;i<100;i++)Check(lib.Filter("我的",i%2==0?"开心 轻松":"调侃 轻松").Count()==expected[i%2],"filter");
                },5);
                Sample("search_pair",()=>{
                    picker.Search.Text="开心 轻松";picker.UpdateLayout();
                    Check(picker.Cards.Items.Count==expected[0],"search");
                    picker.Search.Clear();picker.UpdateLayout();
                });
                var scroll=Descendant<ScrollViewer>(picker.Cards)!;
                Sample("scroll_4",()=>{
                    foreach(var y in new[]{84,168,84,0}){
                        scroll.ScrollToVerticalOffset(y);picker.UpdateLayout();
                        Check(Math.Abs(scroll.VerticalOffset-y)<1.5,"scroll offset "+scroll.VerticalOffset);
                    }
                });
                foreach(double target in new[]{.2,.8,1,.33,0}){
                    scroll.ScrollToVerticalOffset(scroll.ScrollableHeight*target);picker.UpdateLayout();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var start=(int)(scroll.VerticalOffset/84)*5;
                    int end=Math.Min(picker.Cards.Items.Count,(int)Math.Ceiling((scroll.VerticalOffset+scroll.ViewportHeight)/84)*5);
                    for(int i=start;i<end;i++){
                        var item=picker.Cards.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
                        Check(item!=null&&ReferenceEquals(item.DataContext,picker.Cards.Items[i]),"scroll binding "+i);
                        var top=item!.TranslatePoint(new Point(),picker.Cards).Y;
                        Check(Math.Abs(top-(i/5*84-scroll.VerticalOffset))<2,"row position "+i+": "+top);
                        Check(Descendant<Image>(item)?.Source!=null,"missing thumbnail");
                        if(top>=0 && top+80<=scroll.ViewportHeight){
                            var hit=picker.Cards.InputHitTest(item.TranslatePoint(new Point(42,40),picker.Cards)) as DependencyObject;
                            Check(hit!=null&&ItemsControl.ContainerFromElement(picker.Cards,hit)==item,"scroll hit test");
                        }
                    }
                    if(target==1){
                        Shot(picker,Path.Combine(folder,"last-row.png"));
                        picker.Search.Text="接梗";picker.UpdateLayout();
                        Check(scroll.VerticalOffset<1,"search should reset scroll");
                        picker.Search.Clear();picker.UpdateLayout();
                    }
                }
                picker.Search.Text="拍手";
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(picker.Cards.Items.OfType<Card>().Any(c=>c.Id=="clap"),"synonym query in visible picker");
                Shot(picker,Path.Combine(folder,"synonym-search.png"));
                picker.Search.Clear();
                picker.Hide();
                var src=seed.Builtins.Select(c=>StickerInput.File(c.FileName)).ToArray();
                Sample("preview_26",()=>Check(ImportBatch.Scan(src,Array.Empty<string>(),default).Tiles.Count==26,"scan"),5);
                Sample("copy_26",()=>{
                    var tmp=Path.Combine(home,"copy-"+Guid.NewGuid().ToString("N"));
                    var test=new Library(assets,tmp);
                    Check(test.CopyInputs(src,Array.Empty<string>()).ids.Count==26,"copy");
                },5);
                var verified=ImportBatch.Scan(src,Array.Empty<string>(),default).Tiles.Select(t=>t.Input).ToArray();
                var copy=new Library(assets,Path.Combine(home,"verify-"+Guid.NewGuid().ToString("N")));
                Check(copy.CopyInputs(verified,Array.Empty<string>()).ids.Count==26,"selected copy");
                copy.Refresh();
                var inputs=copy.Filter("我的","").ToArray();
                Check(inputs.Count(c=>c.Animated)==2,"imported motion");
                foreach(var card in inputs){
                    var target=Path.Combine(folder,"sample-"+card.Title+".png");
                    Check(Vision.Prepare(card,target)==card.Animated,"visual tagging input");
                    var image=Library.Read(target,0);
                    Check(image.PixelWidth<=(card.Animated?480:320)&&image.PixelHeight<=320,"thumbnail bounds");
                }
                var gif=inputs.First(c=>c.Animated);
                var poster=gif.Image;
                var playing=picker.Play(gif);
                await Task.Delay(130);
                Check(gif.Display!=poster,"no first frame");
                picker.Search.Text="test-no-match";
                await playing;
                Check(gif.Display==poster,"preview cancelled");
                var first=inputs[0];var second=inputs[1];
                first.SetInfo(new Caption("拍手","赞赏",new[]{"开心"},new[]{"称赞表现"},new[]{"拍手"}));
                second.SetInfo(new Caption("鼓掌","欢呼",new[]{"激动"},new[]{"赢得比赛"},new[]{"鼓掌"}));
                Check(copy.Filter("我的","鼓掌").SequenceEqual(new[]{second,first}),"literal match ranks before alias");
                Check(copy.Filter("我的","拍手").SequenceEqual(new[]{first,second}),"bidirectional aliases");
                Check(copy.Filter("我的","拍掌　夸奖").Single()==first,"intersect multiword aliases");
                Check(!copy.Filter("我的","拍手 反击").Any(),"unrelated terms do not match");
                first.SetInfo(new Caption("回击","回复",new[]{"开心"},new[]{"回应挑衅"},new[]{"反击"}));
                Check(copy.Filter("我的","鼓掌").Single()==second&&!copy.Filter("我的","进攻").Any(),"search cache invalidation and no antonym");
                first.SetInfo(new Caption("","测试",new[]{"气鼓鼓"},new[]{"斗图"},new[]{"扭头","睁大眼"}));
                Check(copy.Filter("我的","回头 瞪眼 生气").Single()==first,"motion and emotion aliases");
                Check(!copy.Filter("我的","回头 旋转").Any(),"different motion is not a synonym");
                await ExerciseQueue(assets,Path.Combine(home,"queue-"+Guid.NewGuid().ToString("N")),s=>File.WriteAllText(Path.Combine(folder,"offline.txt"),s));
                File.WriteAllText(report,JsonSerializer.Serialize(Metrics,new JsonSerializerOptions{WriteIndented=true}));exit=0;
            }catch(Exception ex){File.WriteAllText(report,ex.ToString());}
            finally{app.Shutdown();}
        });
        app.Run();return exit;
    }
}
#endif
