#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Interop;

namespace ChatStickers;

internal static partial class Test {
    public static int Order(Application app,string assets,string output){
        Directory.CreateDirectory(output);
        var log=Path.Combine(output,"order.txt");
        void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        int result=1;
        app.Dispatcher.InvokeAsync(async ()=>{
            try{
                var home=Directory.CreateDirectory(Path.Combine(output,Guid.NewGuid().ToString("N"))).FullName;
                var lib=new Library(assets,home){AllowReplies=false};
                string Asset(string id)=>lib.Builtins.Single(c=>c.Id==id).FileName;
                var chosen=new[]{"ready","hop","shield","hug","fix","heart","kiss"};
                lib.Import(chosen.Select(Asset).ToArray());
                lib.Import(new[]{Asset("ready"),Asset("clap")});
                var added=chosen.Append("clap").Reverse().ToArray();
                Check(lib.Filter("全部","").Take(8).Select(c=>c.Title).SequenceEqual(added),"newest before builtins");
                foreach(var f in Directory.GetFiles(lib.UserFiles))
                    File.SetCreationTimeUtc(f,new DateTime(2024,1,1,1,1,1,DateTimeKind.Utc));
                lib.Refresh();
                Check(lib.Filter("我的","").Select(c=>c.Title).SequenceEqual(added),"ties after reload");
                var first=lib.All[0];
                lib.Store.Put(first.Id,new Caption("隐形标签","含义",new[]{"心情"},new[]{"度假"},new[]{"海风"}));
                lib.Refresh();
                Check(lib.Filter("全部","海风").Single().Id==first.Id,"hidden tags searchable");
                var picker=new Picker(lib){ShowActivated=false,Topmost=false,ShowInTaskbar=false,Bench=true};
                picker.Launcher.Stop();
                picker.Open(false);await Task.Delay(120);
                Shot(picker,Path.Combine(output,"library.png"));
                var cell=(ListBoxItem)picker.Cards.ItemContainerGenerator.ContainerFromIndex(0);
                Check(cell.ToolTip==null&&!ToolTipService.GetIsEnabled(cell),"tooltip removed");
                var menu=picker.CreateSortMenu();menu.ShowBelow();await Task.Delay(130);
                ShotMenu(picker,menu,Path.Combine(output,"sort.png"));
                menu.IsOpen=false;
                void Click(int i){
                    var m=picker.CreateSortMenu().Items.OfType<MenuItem>().ElementAt(i);
                    m.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
                Click(1);
                Check(new Library(assets,home).Filter("我的","").Select(c=>c.Title).SequenceEqual(added.Reverse()),"oldest saved");
                Click(0);
                Log("New and old order, ties, hidden tags, duplicate filtering and persistent order passed");
                var ids=lib.All.Select(c=>c.Id).ToArray();
                picker.BeginArrangement();
                await Task.Delay(60);
                Check(picker.ArrangeBar.IsVisible && !picker.SortButton.IsVisible,"edit mode");
                var list=picker.Cards;
                Point At(int index,double x){
                    var item=(ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(index);
                    return item.TranslatePoint(new Point(x,29),picker.CardArea);
                }
                Check(picker.PreviewSlot(At(0,10))==0 && picker.PreviewSlot(At(4,81))==5,"insertion marks");
                var where=picker.PreviewSlot(At(7,20));
                Check(where==7,"second row slot");
                picker.DragPreview.Source=lib.All[0].Image;
                picker.InsertMark.Visibility=picker.DragPreview.Visibility=Visibility.Visible;
                Shot(picker,Path.Combine(output,"drag.png"));
                picker.MoveInDraft(0,where);
                Check(((Card)list.Items[6]).Id==ids[0],"forward movement");
                picker.CancelOrder.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(list.Items.Cast<Card>().Select(c=>c.Id).SequenceEqual(ids) && !lib.HasManual,"cancel");
                picker.BeginArrangement();picker.UpdateLayout();
                picker.MoveInDraft(6,0);
                picker.SaveOrder.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(((Card)list.Items[0]).Id==ids[6],"backward movement");
                var restored=new Library(assets,home);
                Check(restored.Order==StickerOrder.Manual && restored.Filter("全部","").First().Id==ids[6],"manual persists");
                Click(0);Click(2);
                Check(((Card)list.Items[0]).Id==ids[6],"manual reselect");
                picker.UpdateLayout();Shot(picker,Path.Combine(output,"manual.png"));
                var before=lib.Filter("全部","").Select(c=>c.Id).ToArray();
                picker.BeginArrangement();picker.UpdateLayout();
                var scroller=Descendant<ScrollViewer>(list)!;
                scroller.ScrollToVerticalOffset(168);picker.UpdateLayout();
                Check(picker.PreviewSlot(At(15,10))==15,"scroll hit");
                picker.MoveInDraft(15,10);picker.UpdateLayout();
                picker.Hide();
                Check(lib.Filter("全部","").Select(c=>c.Id).SequenceEqual(before),"close cancels edit");
                var subset=restored.Filter("我的","").Reverse().ToList();
                restored.ApplyArrangement("我的",subset);
                Check(restored.Filter("我的","").SequenceEqual(subset) &&
                    restored.Filter("全部","").Skip(8).Select(c=>c.Id).SequenceEqual(ids.Skip(8)),"category sort keeps others");
                restored.Save(ids[0]);restored.Save(ids[1]);
                restored.Import(new[]{Asset("fire")});
                var reopened=new Library(assets,home);
                Check(reopened.Filter("全部","").First().Title=="fire" &&
                    reopened.Filter("我的","").Skip(1).Select(c=>c.Id).SequenceEqual(subset.Select(c=>c.Id)),"new imports on top of manual");
                Check(reopened.Filter("最近","").Select(c=>c.Id).SequenceEqual(new[]{ids[1],ids[0]}),"recent unaffected");
                Log("Drag placements, cancel, save, scroll, category, new imports and recent passed");

                var host=new Window{Width=480,Height=200,ShowActivated=false,ShowInTaskbar=false};
                var box=new TextBox();
                var other=new TextBox();
                host.Content=new StackPanel{Children={box,other}};
                host.Show();host.UpdateLayout();
                var hwnd=new WindowInteropHelper(host).Handle;
                Desktop.TestTarget=hwnd;
                Check(Desktop.PasteTarget(IntPtr.Zero)==hwnd,"tray target");
                Check(!await Task.Run(()=>Desktop.FocusComposer(hwnd,()=>true)),"no composer guard");
                AutomationProperties.SetAutomationId(box,"ChatStickers.Composer");
                AutomationProperties.SetAutomationId(other,"ChatStickers.Composer");
                Check(!await Task.Run(()=>Desktop.FocusComposer(hwnd,()=>true)),"ambiguous composer guard");
                Check(!await Desktop.TryPaste(hwnd,Desktop.GetClipboardSequenceNumber()+1),"changed clipboard guard");
                Check(!await Desktop.TryPaste(new WindowInteropHelper(picker).Handle,0),"wrong window guard");
                host.Close();
                Log("Target ambiguity, no composer, changed clipboard and wrong-window guards passed");
                result=0;
            }catch(Exception e){Log(e.ToString());}
            finally{app.Shutdown();}
        });
        app.Run();return result;
    }
}
#endif
