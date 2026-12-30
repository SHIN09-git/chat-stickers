#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ChatStickers;

internal static partial class Test {
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
    static extern int GetCurrentPackageFamilyName(ref uint length,System.Text.StringBuilder name);
    public static int Manage(Application app,string assets,string output){
        Directory.CreateDirectory(output);
        var log=Path.Combine(output,"manage.txt");
        void Log(string s)=>File.AppendAllText(log,s+Environment.NewLine);
        static void Click(ButtonBase b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        int exit=1;
        app.Dispatcher.InvokeAsync(async ()=>{
          try{
            var home=Directory.CreateDirectory(Path.Combine(output,Guid.NewGuid().ToString("N"))).FullName;
            var lib=new Library(assets,home){AllowReplies=false};
            var sandbox=Directory.CreateDirectory(Path.Combine(home,"recycled")).FullName;
            void FakeRecycle(string path){
                if(Path.GetDirectoryName(path)!=lib.UserFiles)throw new InvalidOperationException();
                File.Move(path,Path.Combine(sandbox,Path.GetFileName(path)));
            }
            var picker=new Picker(lib){ShowActivated=false,Topmost=false,ShowInTaskbar=false,Bench=true};
            picker.Launcher.Stop();
            picker.Open(false);await Task.Delay(90);
            var menu=picker.CreateMoreMenu();
            menu.ShowBelow();await Task.Delay(130);
            ShotMenu(picker,menu,Path.Combine(output,"more.png"));
            var entries=menu.Items.OfType<MenuItem>().ToArray();
            Check(entries.Length==7&&entries.Count(i=>i.IsCheckable)==2,"menu options");
            menu.IsOpen=false;
            var folder=entries.Single(x=>x.Header.ToString()=="打开图库文件夹");
            // Use a temporary library only. Never launch a real window from the regression suite.
            var aside=Path.Combine(home,"aside");
            Directory.Move(lib.UserFiles,aside);
            File.WriteAllText(lib.UserFiles,"keep");
            folder.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(picker.Status.Text.Contains("同名文件") && File.ReadAllText(lib.UserFiles)=="keep","path collision");
            picker.Open(false);
            Check(lib.FolderUnavailable && picker.Status.Text.Contains("不可用"),"reopen after collision");
            Check(new Library(assets,home).FolderUnavailable,"startup after collision");
            Shot(picker,Path.Combine(output,"folder-error.png"));
            File.Move(lib.UserFiles,Path.Combine(home,"preserved-file"));
            System.Diagnostics.ProcessStartInfo? launched=null;
            picker.Folder(cmd=>launched=cmd);
            Check(Directory.Exists(lib.UserFiles) && launched!=null && !launched.UseShellExecute &&
                  Path.GetFileName(launched.FileName)=="explorer.exe" && Path.IsPathFullyQualified(launched.FileName) &&
                  launched.ArgumentList.Single()==Desktop.ExplorerPath(lib.UserFiles),"missing folder and explorer command");
            Check(Desktop.ShellPath(@"\\?\C:\图库 空格\library")==@"C:\图库 空格\library" &&
                  Desktop.ShellPath(@"\\?\UNC\server\share\library")==@"\\server\share\library","shell paths");
            var local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                   "StickerFolderTest-"+Guid.NewGuid().ToString("N"));
            // An external shell must receive the physical AppData path when launched under MSIX.
            Directory.CreateDirectory(local);
            try{
                var actual=Desktop.FolderCommand(local).ArgumentList.Single();
                var family=new System.Text.StringBuilder(256);
                uint len=(uint)family.Capacity;
                if(GetCurrentPackageFamilyName(ref len,family)==0){
                    var backing=Path.Combine(Path.GetDirectoryName(local)!,"Packages",family.ToString(),"LocalCache","Local",Path.GetFileName(local));
                    if(Directory.Exists(backing))Check(string.Equals(actual,backing,StringComparison.OrdinalIgnoreCase),"redirected AppData folder");
                }
                Check(Directory.Exists(actual),"resolved folder exists");
                Log("AppData folder redirected: "+!string.Equals(local,actual,StringComparison.OrdinalIgnoreCase));
            }finally{Directory.Delete(local);}
            picker.Folder(_=>throw new System.ComponentModel.Win32Exception(2));
            Check(picker.Status.Text.Contains("Win + R")&&picker.Status.Text.Contains(Desktop.ExplorerPath(lib.UserFiles)),"launcher failure");
            picker.Folder(_=>throw new UnauthorizedAccessException());
            Check(picker.Status.Text.Contains("权限"),"permission denied");
            picker.Open(false);
            Check(!lib.FolderUnavailable && picker.Status.Text=="","recover after access restored");
            Log("Folder command, missing folder, collision, access errors, startup and recovery OK");
            entries[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Task.Delay(80);
            Check(picker.Managing && !picker.RemoveSelected.IsEnabled && !picker.SortButton.IsVisible,"management");
            var list=picker.Cards;
            var box=picker.managementSelection;
            void Tab(string tab){
                picker.Categories.Children.OfType<RadioButton>().Single(b=>b.Content.ToString()==tab).IsChecked=true;
                picker.UpdateLayout();
            }
            Point At(int n,double x=45,double y=35)=>
                ((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(n)).TranslatePoint(new Point(x,y),picker.CardArea);
            bool Selected(params int[] indices)=>list.SelectedItems.Cast<Card>().Select(t=>list.Items.IndexOf(t)).Order().SequenceEqual(indices);
            void Begin(Point pos,bool toggle=false)=>Check(box.Begin(pos,toggle),"gesture rejected");
            void Escape()=>picker.CardArea.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(picker)!,0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            Shot(picker,Path.Combine(output,"manage.png"));
            Check(!box.Begin(new Point(picker.CardArea.ActualWidth-4,30)),"scrollbar");
            Begin(At(14));box.Finish();Check(Selected(14),"single");
            Begin(At(1,10,8));box.Move(At(8,79,61));
            Check(Selected(1,2,3,6,7,8,14),"additive rectangle");
            Shot(picker,Path.Combine(output,"box.png"));
            box.Move(At(2));Check(Selected(1,2,14),"shrink");
            Escape();Check(Selected(14)&&picker.Managing&&!box.Active,"cancel drag");
            Begin(At(8));box.Move(At(1));box.Finish();
            Check(Selected(1,2,3,6,7,8,14),"reverse rectangle");
            Begin(At(7),true);box.Move(At(1));box.Finish();
            Check(Selected(3,8,14),"toggle rectangle");
            Begin(At(1));box.Move(At(4));picker.CardArea.ReleaseMouseCapture();
            Check(Selected(3,8,14)&&!box.Active,"lost capture");
            var clip=Desktop.GetClipboardSequenceNumber();
            await picker.Send((Card)list.Items[0],false);
            Check(picker.IsVisible&&lib.Recent.Count==0&&Desktop.GetClipboardSequenceNumber()==clip,"no paste in management");
            Shot(picker,Path.Combine(output,"selected.png"));
            Click(picker.RemoveSelected);picker.UpdateLayout();
            Check(picker.ConfirmLayer.IsVisible && !picker.PanelBody.IsEnabled,"confirmation");
            Shot(picker,Path.Combine(output,"confirm-default.png"));
            Escape();
            Check(Selected(3,8,14)&&!picker.ConfirmLayer.IsVisible&&lib.HiddenCount==0,"cancel deletion");
            Click(picker.RemoveSelected);
            await picker.DeleteConfirmed(FakeRecycle);
            Check(lib.HiddenCount==3&&list.Items.Count==23&&picker.RestorePack.IsVisible,"bundled removed");
            var reload=new Library(assets,home);
            reload.SelectOrder(StickerOrder.Oldest);
            Check(reload.Filter("全部","").Count()==23 && reload.Builtins.All(c=>File.Exists(c.FileName)),"hidden after restart");
            Click(picker.RestorePack);
            Check(lib.HiddenCount==0 && list.Items.Count==26,"builtins restored");
            Log("More menu, checks, click, reverse/resize, toggle, Escape, capture, no paste, confirmation, hide and restore OK");
            var original=lib.Builtins.Select(c=>c.FileName).ToArray();
            Check(lib.Import(original).added==26,"fixture copy");
            Click(picker.ManageDone);
            picker.BeginManagement();
            picker.UpdateLayout();
            Check(list.Items.Count==52,"long list");
            var wheel=Descendant<ScrollViewer>(list)!;
            Begin(new Point(7,6));box.Move(new Point(At(0).X,picker.CardArea.ActualHeight+50));
            for(int i=0;i<80&&wheel.VerticalOffset<wheel.ScrollableHeight;i++)await Task.Delay(25);
            Check(wheel.VerticalOffset>340&&Selected(Enumerable.Range(0,11).Select(i=>i*5).ToArray()),"scroll selection across recycled rows");
            Shot(picker,Path.Combine(output,"scroll.png"));
            box.Finish(true);Check(list.SelectedItems.Count==0,"cancel scroll");
            Tab("我的");picker.ManageAll.IsChecked=true;Click(picker.ManageAll);
            Check(list.SelectedItems.Count==26&&picker.ManageAll.IsChecked==true,"select all");
            picker.Search.Text="hop";picker.UpdateLayout();
            Check(list.SelectedItems.Count==0&&list.Items.Count==1,"filtered selection clear");
            picker.ManageAll.IsChecked=true;Click(picker.ManageAll);
            Check(list.SelectedItems.Count==1,"select only matches");
            picker.Search.Clear();Tab("全部");Check(list.SelectedItems.Count==0,"category selection clear");
            Log("Recycled rows, filtered select-all, category and search safety OK");

            var mine=lib.Filter("我的","").ToArray();
            var animated=mine.First(c=>c.Animated);
            var still=mine.First(c=>!c.Animated);
            var failed=mine.Last(c=>!c.Animated);
            var builtin=lib.Builtins[3];
            var targets=new[]{animated,still,failed,builtin};
            lib.Store.Put(animated.Id,new Caption("test","ok",new[]{"happy"},new[]{"hello"},new[]{"yay"}));
            foreach(var c in targets){list.SelectedItems.Add(c);lib.Save(c.Id);}
            lib.ApplyArrangement("全部",lib.All.ToArray());
            TagStore.WriteJson(Path.Combine(home,"reactions.json"),targets.Select(t=>t.Id));
            Click(picker.RemoveSelected);picker.UpdateLayout();
            Shot(picker,Path.Combine(output,"confirm.png"));
            Click(picker.CancelRemoval);Check(list.SelectedItems.Count==4&&File.Exists(still.FileName),"button cancel");
            Click(picker.RemoveSelected);
            using(var held=new FileStream(failed.FileName,FileMode.Open,FileAccess.Read,FileShare.None)){
                await picker.DeleteConfirmed(FakeRecycle);
            }
            Check(!File.Exists(animated.FileName)&&!File.Exists(still.FileName)&&File.Exists(failed.FileName),"locked file preserved");
            Check(File.Exists(builtin.FileName)&&lib.HiddenCount==1&&original.All(File.Exists),"never remove bundled assets");
            Check(list.SelectedItems.Count==1 && ((Card)list.SelectedItems[0]!).Id==failed.Id,"failed stays selected");
            Check(!File.Exists(animated.Cover)&&lib.Store.Get(animated.Id)==null,"poster and tag cache cleanup");
            foreach(var file in new[]{"added.json","order.json","picker.json","reactions.json"}){
                var saved=File.ReadAllText(Path.Combine(home,file));
                Check(saved.Contains(failed.Id)&&!saved.Contains(still.Id)&&!saved.Contains(animated.Id),"metadata "+file);
            }
            var fresh=new Library(assets,home);
            Check(fresh.All.Count==49&&fresh.Recent.SequenceEqual(new[]{failed.Id}),"restart");
            Log("Mixed deletion, locked item retry, tag, poster, order, history and restart OK");
            var removed=new[]{animated,still}.Select(card=>original.Single(file=>
                Path.GetFileNameWithoutExtension(file)==card.Title)).ToArray();
            Check(lib.Import(removed).added==2,"can reimport both deleted images");
            Click(picker.ManageDone);picker.BeginManagement();
            Tab("我的");picker.ManageAll.IsChecked=true;Click(picker.ManageAll);Click(picker.RemoveSelected);
            picker.UpdateLayout();
            Shot(picker,Path.Combine(output,"confirm-personal.png"));
            Check(picker.ConfirmNote.Text.Contains("原文件"),"personal scope");
            Click(picker.CancelRemoval);Tab("全部");
            picker.ManageAll.IsChecked=true;Click(picker.ManageAll);Click(picker.RemoveSelected);
            var rest=Directory.CreateDirectory(Path.Combine(sandbox,"rest")).FullName;
            await picker.DeleteConfirmed(path=>File.Move(path,Path.Combine(rest,Path.GetFileName(path))));
            picker.UpdateLayout();
            Check(list.Items.Count==0&&picker.Empty.IsVisible&&!picker.ManageAll.IsEnabled&&!picker.RemoveSelected.IsEnabled,"empty library");
            Check(new Library(assets,home).All.Count==0 && lib.HiddenCount==26,"empty library persists");
            Shot(picker,Path.Combine(output,"empty.png"));
            Click(picker.RestorePack);
            Check(list.Items.Count==26 && !lib.Filter("我的","").Any(),"restore only builtins");
            Log("Select-all, empty state, restart, and restore only builtins OK");
            picker.Hide();
            Check(!picker.Managing && list.SelectionMode==SelectionMode.Single,"management closed");
            await CheckPendingDelete(assets,home);
            Log("Recognition race, changed file and queue pruning OK");
            var testRoot=Path.Combine(output,Guid.NewGuid().ToString("N"));
            var loc=new LibraryLocation(Path.Combine(testRoot,"default"));
            var first=loc.Open(assets);
            Check(first.Import(original).added==26,"seed library");
            first.SelectOrder(StickerOrder.Oldest);
            first.Save(first.All[0].Id);
            var label=Path.Combine(first.Home,"tags",first.All[0].Id+".json");
            File.WriteAllText(label,"{}");
            var place=Directory.CreateDirectory(Path.Combine(testRoot,"存放位置 (A)")).FullName;
            var target=loc.Destination(place,first.Home);
            File.WriteAllText(Path.Combine(first.UserFiles,"not-a-sticker.png"),"ignore");
            var testPicker=new Picker(first,location:loc){Bench=true};
            testPicker.Launcher.Stop();
            await testPicker.SwitchHome(target,true);
            var copy=loc.Open(assets);
            Check(copy.All.Count==52&&copy.Recent.SequenceEqual(first.Recent)&&copy.Order==StickerOrder.Oldest&&
                Directory.GetFiles(copy.UserFiles).Length==26&&File.Exists(label)&&
                File.Exists(Path.Combine(target,"tags",Path.GetFileName(label))),"copies managed images and metadata");
            Check(testPicker.CreateMoreMenu().Items.OfType<MenuItem>().Any(m=>m.Header.ToString()=="恢复默认图库"),"restore option");
            foreach(var file in Directory.GetFiles(copy.UserFiles))
                Check(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(Path.Combine(first.UserFiles,Path.GetFileName(file)))),"image bytes");
            copy.Paste=!first.Paste;copy.Save();
            Directory.Move(target,target+"-off");
            try{loc.Open(assets);throw new Exception("missing location");}catch(IOException){}
            Directory.Move(target+"-off",target);
            await testPicker.SwitchHome(loc.Default,false);
            Check(!loc.Custom&&loc.Open(assets).Paste==first.Paste,"restore original");
            await testPicker.SwitchHome(target,false);
            Check(loc.Open(assets).Paste==copy.Paste,"reconnect without overwriting");
            var collision=Directory.CreateDirectory(Path.Combine(testRoot,"collision","ChatStickers-Windows"));
            foreach(var item in new[]{collision.FullName,first.UserFiles}){
                try{loc.Destination(item,copy.Home);throw new Exception("invalid location accepted");}catch(IOException){}
            }
            Check(loc.Open(assets).Home==target,"pointer unchanged after collision");
            Log("Library copy, reconnect, restore, offline and collision OK");exit=0;
          }catch(Exception e){Log(e.ToString());}
          finally{app.Shutdown();}
        });
        app.Run();return exit;
    }

    static async Task CheckPendingDelete(string assets,string dir){
        var home=Path.Combine(dir,"queue");
        var lib=new Library(assets,home){AllowReplies=true};
        var original=lib.Builtins.Skip(3).Take(3).Select(c=>c.FileName).ToArray();
        lib.Import(original);
        var users=lib.Filter("我的","").ToArray();
        var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var q=new Recognition(lib,async (batch,token)=>{
            await gate.Task;
            return batch.ToDictionary(c=>c.Id,_=>new Caption("a","b",new[]{"c"},new[]{"d"},new[]{"e"}));
        });
        q.Fill();
        File.Copy(original[0],users[0].FileName,true);
        var removal=await lib.RemoveAsync(users.Take(2),q,f=>File.Move(f,Path.Combine(home,"removed.png")));
        Check(removal.Removed.SetEquals(new[]{users[1].Id})&&removal.Failed==1,"reject changed file");
        Check(!File.ReadAllText(Path.Combine(home,"queue.json")).Contains(users[1].Id),"queue updated");
        Check(lib.Import(new[]{original[1]}).added==1,"reimport before reply");
        gate.SetResult(true);await q.Completion;
        Check(lib.Store.Get(users[1].Id)==null&&lib.Store.Get(users[2].Id)!=null&&q.Remaining==0,"late reply");
    }
}
#endif
