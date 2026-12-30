#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChatStickers;
internal static partial class Test {
    public static int Launcher(Application app,string assets,string output){
        var log=Path.Combine(output,"launcher.txt");File.WriteAllText(log,"");
        void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        int status=1;
        app.Dispatcher.InvokeAsync(async ()=>{
            try{
                var testDir=Directory.CreateDirectory(Path.Combine(output,"launcher-fixture")).FullName;
                var lib=new Library(assets,testDir){AllowReplies=true};
                var picker=new Picker(lib,new Recognition(lib,(_,_)=>throw new InvalidOperationException("unexpected recognition")));
                var smile=picker.Launcher;
                smile.ResetAnchor();
                var canvas=new Canvas{Background=Brushes.White};
                var host=new Window{Title="表情库 · 布局测试",Width=710,Height=385,Content=canvas,
                    WindowStartupLocation=WindowStartupLocation.CenterScreen};
                var model=new Button{Content="选择模型",Width=108,Height=32};
                var upload=new Button{Content="+",Width=34,Height=32};
                canvas.Children.Add(model);Canvas.SetLeft(model,473);Canvas.SetTop(model,278);
                canvas.Children.Add(upload);Canvas.SetLeft(upload,360);Canvas.SetTop(upload,278);
                var meter=new ProgressBar{Width=22,Height=22,Value=33};
                canvas.Children.Add(meter);Canvas.SetLeft(meter,442);Canvas.SetTop(meter,283);
                host.Show();host.UpdateLayout();
                var h=new WindowInteropHelper(host).Handle;Desktop.TestTarget=h;
                await Task.Delay(350);
                var scale=Anchor.Scale(h);var frame=Anchor.Client(h);
                var found=await Task.Run(()=>Anchor.Find(h,frame,scale));
                Log($"frame {frame}, scale {scale}, slot {found}");
                Check(!found.IsEmpty,"model anchor not found");
                var modelPos=model.PointToScreen(new Point(0,0));
                Check(found.Right<modelPos.X-32*scale && found.Left>modelPos.X-78*scale,"neighbor overlap");
                foreach(var dpi in new[]{1.0,1.25,1.5,2.0}){
                    var area=new Rect(0,0,710*dpi,385*dpi);
                    var selector=new Rect(473*dpi,278*dpi,108*dpi,32*dpi);
                    var gap=Anchor.Slot(area,selector,dpi,new[]{selector});
                    Check(Math.Abs((selector.Left-gap.Left-gap.Width*.5)/dpi-52)<.1,"reserve width");
                    var other=new Rect(424*dpi,283*dpi,28*dpi,22*dpi);
                    var shifted=Anchor.Slot(area,selector,dpi,new[]{selector,other});
                    Check(!shifted.IsEmpty && shifted.Right<other.Left,"visible context indicator");
                }
                Log("default left shift 32 DIP and spacing with/without meter: 100%, 125%, 150%, 200% passed");
                smile.DisplayAt(found);
                Shot(smile,Path.Combine(output,"face.png"));
                var margin=(meter.PointToScreen(new Point(0,0)).X-found.Right)/scale;
                Log($"gap before context control in mock window: {margin:F1} DIP");
                Check(margin>0,"context gap");
                var preview=new Border{Width=30,Height=30,Background=new VisualBrush((Visual)smile.Content)};
                canvas.Children.Add(preview);
                var pos=canvas.PointFromScreen(found.TopLeft);
                Canvas.SetLeft(preview,pos.X);Canvas.SetTop(preview,pos.Y);
                Shot(host,Path.Combine(output,"test-position.png"));
                canvas.Children.Remove(preview);
                var popup=Anchor.PopupRect(found,new Rect(-1200,60,1024,800),1.25);
                Check(popup.Left>=-1200 && popup.Right<=-176 && popup.Top>=60 && popup.Bottom<=860,"screen clamp");
                var forced=Anchor.Clamp(frame,new Point(frame.Left+160,frame.Bottom-105),scale);
                smile.Remember(forced,frame,scale);
                Check(smile.Manual,"drag save");smile.Toggle(false);
                var second=new Smile(picker,testDir);
                Check(second.Manual&&!second.Enabled,"settings restore");second.Stop();
                smile.ResetAnchor();Check(!smile.Manual&&smile.Enabled,"reset");
                smile.Hide();
                Log("model slot, neighbor gap, negative origin, placement save/reset and disabled mode passed");
                picker.Open(true,found);await Task.Delay(180);
                void CheckGrid(){
                    var list=picker.Cards;
                    list.UpdateLayout();
                    Rect Cell(int n){
                        var item=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(n);
                        var tile=(Border)item.Template.FindName("Tile",item);
                        return new Rect(tile.TranslatePoint(new Point(),list),tile.RenderSize);
                    }
                    var first=Cell(0);
                    Check(Enumerable.Range(1,4).All(i=>Cell(i).Top==first.Top && Cell(i).Left>Cell(i-1).Right)
                        && Cell(5).Left==first.Left && Cell(5).Top>first.Bottom,"five columns");
                    Check(Cell(19).Bottom<=list.ActualHeight && Cell(19).Right<=list.ActualWidth &&
                        Cell(20).Top>=list.ActualHeight-1,"four full rows");
                }
                CheckGrid();
                Shot(picker,Path.Combine(output,"no-badges.png"));
                Check(picker.Status.Text.Length==0 && !picker.Status.IsVisible,"unexpected idle message");
                picker.Search.Text="noresult";
                await Task.Delay(125);
                Check(picker.Cards.Items.Count==0 && picker.Empty.IsVisible,"empty state");
                Shot(picker,Path.Combine(output,"empty.png"));
                picker.Search.Clear();
                await Task.Delay(120);
                picker.Status.Text="导入中…";
                await Task.Delay(100);Check(picker.Status.IsVisible,"operation status missing");
                CheckGrid();
                Log("5 x 4 thumbnails fit with and without status bar");
                Shot(picker,Path.Combine(output,"status.png"));
                picker.Status.Text="";
                await Task.Delay(100);Check(!picker.Status.IsVisible,"idle bar");
                Log("empty search and conditional status bar passed");
                Check(((ListBoxItem)picker.Cards.ItemContainerGenerator.ContainerFromIndex(0)).ToolTip==null,"unexpected label popup");
                var card=lib.Builtins.First(x=>x.Id=="kiss");
                var play=picker.Play(card);
                await Task.Delay(380);var a=card.Display;
                Shot(picker,Path.Combine(output,"smile-hover-one.png"));
                await Task.Delay(480);var b=card.Display;
                Shot(picker,Path.Combine(output,"smile-hover-two.png"));
                Check(a!=b,"motion changed");
                picker.Hide();await play;
                Check(card.Display==card.Image,"reset to poster");
                host.Close();Log("hover playback and reset passed");
                await ExerciseQueue(assets,Path.Combine(output,"launcher-fixture","offline-"+Guid.NewGuid().ToString("N")[..6]),Log);
                status=0;
            }catch(Exception e){Log(e.ToString());}
            finally{app.Shutdown();}
        });
        app.Run();return status;
    }
}
#endif
