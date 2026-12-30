#if DEBUG
using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Input;

namespace ChatStickers;
internal static partial class Test {
    static ContextMenu? FindMenu(DependencyObject root){
        if(root is ContextMenu menu)return menu;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            if(FindMenu(VisualTreeHelper.GetChild(root,i)) is ContextMenu found)return found;
        return null;
    }
    static void ShotMenu(Window window,ContextMenu menu,string file){
        menu.UpdateLayout();window.UpdateLayout();
        var scale=VisualTreeHelper.GetDpi(window);
        var layer=new DrawingVisual();
        var origin=window.PointFromScreen(menu.PointToScreen(new Point()));
        using(var dc=layer.RenderOpen()){
            dc.DrawRectangle(new VisualBrush(window),null,new Rect(window.RenderSize));
            dc.DrawRectangle(new VisualBrush(menu),null,new Rect(origin,menu.RenderSize));
        }
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth*scale.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight*scale.DpiScaleY),scale.PixelsPerInchX,scale.PixelsPerInchY,PixelFormats.Pbgra32);
        bitmap.Render(layer);Motion.SavePng(bitmap,file);
    }
    static async Task CheckBoxSelection(ImportWindow view,string output,Action<string> log){
        view.UpdateLayout();
        await Task.Delay(110);
        var list=view.GridView;
        var surface=view.SelectionSurface;
        Point At(int n,double x=45,double y=43)=>
            ((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(n)).TranslatePoint(new Point(x,y),surface);
        bool Selected(params int[] indices)=>list.SelectedItems.Cast<ImportTile>().Select(t=>list.Items.IndexOf(t)).Order().SequenceEqual(indices);
        void Start(Point p,bool toggle=false)=>Check(view.BeginBox(p,toggle),"begin box select");
        Check(!view.BeginBox(new Point(surface.ActualWidth-6,54)),"scrollbar blocked");
        Start(At(14));view.MoveBox(At(14,46,44));view.FinishBox();
        Check(Selected(14),"click under drag threshold");
        Start(At(0,10,10));view.MoveBox(At(7,79,70));
        Check(Selected(0,1,2,5,6,7,14)&&view.Confirm.Content.ToString()=="导入 7 张","add rectangle and count");
        await Task.Delay(75);
        Shot(view,Path.Combine(output,"box-selection.png"));
        view.MoveBox(At(1));
        Check(Selected(0,1,14),"shrink box");
        view.FinishBox();
        Check(view.SelectionBox.Visibility==Visibility.Collapsed,"overlay after release");
        Start(At(7));view.MoveBox(At(0));
        Check(surface.IsMouseCaptured,"capture during drag");
        surface.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(view)!,0,Key.Escape)
            {RoutedEvent=Keyboard.PreviewKeyDownEvent});
        Check(Selected(0,1,14) && !surface.IsMouseCaptured && view.IsVisible,"escape restores without closing");
        Start(At(7));view.MoveBox(At(0));surface.ReleaseMouseCapture();
        Check(Selected(0,1,14)&&view.SelectionBox.Visibility==Visibility.Collapsed,"lost capture restores selection");
        Start(At(7));view.MoveBox(At(0));view.FinishBox();
        Check(Selected(0,1,2,5,6,7,14),"backwards drag");
        Start(At(7),true);view.MoveBox(At(1));view.FinishBox();
        Check(Selected(0,5,14),"toggle box");
        Start(At(14));view.FinishBox();Check(Selected(0,5),"click to remove");
        list.UnselectAll();
        Start(new Point(7,6));view.MoveBox(new Point(At(0).X,surface.ActualHeight+60));
        for(int i=0;i<30 && At(0).Y>=0;i++)await Task.Delay(25);
        Check(At(0).Y<0 && Selected(0,5,10,15,20),"scroll across rows");
        Shot(view,Path.Combine(output,"box-scroll.png"));
        view.MoveBox(new Point(At(0).X,-12));
        for(int i=0;i<30 && At(0).Y<42;i++)await Task.Delay(25);
        view.FinishBox(cancel:true);
        Check(At(0).Y>=42 && Selected(),"scroll up and cancel");
        log("Marquee: single click, add, shrink, reverse, Esc, lost capture, Ctrl toggle, scroll both ways, counter and scrollbar OK");
    }
    public static int Sources(Application app,string assets,string output,bool countLocal){
        var log=Path.Combine(output,"sources.txt");
        File.WriteAllText(log,"");
        void Log(string msg)=>File.AppendAllText(log,msg+"\n");
        int status=1;
        app.Dispatcher.InvokeAsync(async ()=>{
            try{
                var dir=Directory.CreateDirectory(Path.Combine(output,"sources-"+Guid.NewGuid().ToString("N")[..8])).FullName;
                var lib=new Library(assets,Path.Combine(dir,"test-library")){AllowReplies=true};
                int calls=0;
                Task<Dictionary<string,Caption>> Fake(Card[] input,CancellationToken token){
                    calls+=input.Length;
                    return Task.FromResult(input.ToDictionary(x=>x.Id,x=>new Caption("测试","图",new[]{"开心"},new[]{"庆祝"},new[]{"跳跃"})));
                }
                var picker=new Picker(lib,new Recognition(lib,Fake));
                var qq=Directory.CreateDirectory(Path.Combine(dir,@"Tencent Files\12345678\nt_qq\nt_data\Emoji\personal_emoji\Ori")).FullName;
                var qq2=Directory.CreateDirectory(Path.Combine(dir,@"Tencent Files\23456789\nt_qq\nt_data\Emoji\personal-emoji\Ori")).FullName;
                var other=Directory.CreateDirectory(Path.Combine(dir,@"Tencent Files\12345678\nt_qq\nt_data\Pic")).FullName;
                string Asset(string id)=>lib.Builtins.First(x=>x.Id==id).FileName;
                var originals=lib.Builtins.Take(23).Select(c=>c.FileName).ToArray();
                for(int i=0;i<originals.Length;i++)File.Copy(originals[i],Path.Combine(qq,i+".jpg"));
                File.Copy(originals[0],Path.Combine(qq,"duplicate.jpg"));
                File.WriteAllText(Path.Combine(qq,"invalid.jpg"),"bad data is skipped");
                // File names, selection order, modification times and creation order deliberately disagree.
                var epoch=new DateTime(2025,4,1,12,0,0,DateTimeKind.Utc);
                foreach(var file in Directory.GetFiles(qq)){
                    var index=int.TryParse(Path.GetFileNameWithoutExtension(file),out var num)?num:-1;
                    File.SetCreationTimeUtc(file,epoch.AddHours(index==8?25:index==5?25:index));
                    File.SetLastWriteTimeUtc(file,epoch.AddDays(6).AddMinutes(-index));
                }
                File.Copy(Asset("kiss"),Path.Combine(qq2,"webp.jpg"));
                var rawPath=Path.Combine(other,"extensionless");
                File.Copy(Asset("hop"),rawPath);
                File.Copy(Asset("fire"),Path.Combine(other,"chat.png"));
                var roots=new[]{dir,Path.Combine(dir,"Tencent Files")};
                var active=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                StickerAccount Account(string file)=>StickerAccount.CacheOwner(Path.Combine(file,"sample"))!;
                foreach(var folder in new[]{qq,qq2})active.Add(Account(folder).Home);
                StickerAccount.TestLogin=profile=>active.Contains(profile.Home);
                var q=StickerSources.FindQQAccounts(roots).OrderBy(f=>f.Label).ToList();
                Check(q.Count==2&&!q.Any(x=>x.Label.Contains("12345678")),"masked accounts");
                var b=ImportBatch.Scan(new[]{StickerInput.File(rawPath)},Array.Empty<string>(),default);
                Check(b.Tiles.Count==1 && b.Tiles[0].Animated,"extensionless");
                Check(StickerSources.Manual(Path.GetDirectoryName(qq)!).Images(default).Count()==25,"manual folder");
                Check(!StickerSources.LocalFile(@"\\other\share\img.gif"),"network path");
                Log("Both QQ paths, account separation, private labels, extensionless and misnamed animations OK");
                picker.Open(false);
                await Task.Delay(160);
                Shot(picker,Path.Combine(output,"picker-import.png"));
                picker.ImportButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Task.Delay(220);
                Check(picker.ImportOptions.IsOpen && picker.ImportOptions.Items.Count==5,"import menu");
                ShotMenu(picker,picker.ImportOptions,Path.Combine(output,"import-menu.png"));
                picker.ImportOptions.IsOpen=false;
                await Task.Delay(100);
                var view=new ImportWindow(ImportFrom.QQ,lib){Owner=picker};
                view.Show();
                view.TestFolders=q;await view.Start();
                Check(view.GridView.Items.Count==23&&view.GridView.SelectedItems.Count==0,"filtered and initially unselected");
                view.Accounts.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Task.Delay(160);
                var options=PresentationSource.CurrentSources.Cast<PresentationSource>().Select(p=>p.RootVisual)
                    .OfType<FrameworkElement>().Select(p=>FindMenu(p)).FirstOrDefault(m=>m?.PlacementTarget==view.Accounts);
                if(options!=null){
                    ShotMenu(view,options,Path.Combine(output,"import-accounts.png"));
                    options.IsOpen=false;
                }
                Check(!view.Confirm.IsEnabled&&!Directory.EnumerateFiles(lib.UserFiles).Any(),"preview wrote to library");
                string[] Top()=>view.GridView.Items.Cast<ImportTile>().Take(3).Select(t=>Path.GetFileName(t.Input.FileName!)).ToArray();
                Check(Top().SequenceEqual(new[]{"5.jpg","8.jpg","22.jpg"}),"creation and last write tie-break");
                File.SetCreationTimeUtc(Path.Combine(qq,"16.jpg"),epoch.AddHours(30));
                await view.Switch(q[0]);
                Check(Top().SequenceEqual(new[]{"16.jpg","5.jpg","8.jpg"}),"fresh scan results");
                await CheckBoxSelection(view,output,Log);
                view.GridView.SelectedItems.Add(view.GridView.Items[3]);view.GridView.SelectedItems.Add(view.GridView.Items[0]);
                await Task.Delay(180);
                Shot(view,Path.Combine(output,"qq-import.png"));
                view.GridView.SelectAll();
                Check(view.All.IsChecked==true && view.Confirm.IsEnabled && view.Confirm.Content.ToString()=="导入 23 张","all counts");
                var gridIds=view.GridView.Items.Cast<ImportTile>().Select(t=>t.Input.Expected!).ToArray();
                var chosen=view.SelectedInputs();
                Check(chosen.Select(t=>t.Expected).Reverse().SequenceEqual(gridIds),"selection order");
                await view.Switch(q[1]);
                Check(view.GridView.Items.Count==1 && view.GridView.SelectedItems.Count==0,"account switch");
                view.UpdateLayout();
                var cell=(ListBoxItem)view.GridView.ItemContainerGenerator.ContainerFromIndex(0);
                var icon=(Image)cell.Template.FindName("Thumb",cell);
                var cover=icon.Source;
                cell.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
                await Task.Delay(430);
                Check(cover!=null&&cover!=icon.Source,"animated sticker hover");
                cell.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
                await Task.Delay(100);
                Check(cover==icon.Source,"reset on leave");
                Log("import preview animation and reset OK");
                view.Close();
                await picker.ImportInputs(chosen,false);
                Check(calls==0&&lib.Filter("我的","").Count()==23,"local only");
                Check(lib.Filter("我的","").Select(c=>c.Id).SequenceEqual(gridIds),"newest first after import");
                Check(new Library(assets,lib.Home).Filter("我的","").Select(c=>c.Id).SequenceEqual(gridIds),"order persisted");
                Log("Newest first with ties, refresh, selection and imported library order OK");
                foreach(var file in originals){
                    var src=File.ReadAllBytes(file);
                    var imported=lib.Filter("我的","").Single(c=>File.ReadAllBytes(c.FileName).SequenceEqual(src));
                    Check(Path.GetExtension(imported.FileName)==Path.GetExtension(file),"restored extension");
                }
                Check(Directory.GetFiles(qq).Length==25,"source untouched");
                var again=ImportBatch.Scan(q[0].Images(default),lib.All.Select(x=>x.Id),default);
                Check(again.Tiles.Count==0&&again.Duplicates==24&&again.Skipped==1,"repeat");
                Log("Preview, select all, byte-identical originals, local-only, existing and in-batch duplicate checks passed");
                var changed=ImportBatch.Scan(q[1].Images(default),Array.Empty<string>(),default).Tiles.Single().Input;
                File.Copy(Asset("fire"),changed.FileName!,true);
                Check(lib.CopyInputs(new[]{changed},Array.Empty<string>()).skipped==1,"changed after preview");
                var invalid=Directory.CreateDirectory(Path.Combine(dir,"unreadable")).FullName;
                File.WriteAllText(Path.Combine(invalid,"cache"),"not a standard file");
                var chooser=new ImportWindow(ImportFrom.QQ,lib){Owner=picker,
                    TestFolders=new(){q[0] with{Folder=invalid}}};
                chooser.Show();
                await chooser.Start();
                await Task.Delay(120);
                Shot(chooser,Path.Combine(output,"qq-empty.png"));
                Check(chooser.GridView.Items.Count==0,"unsupported content");
                var data=new DataObject();
                data.SetData("image/gif",new MemoryStream(File.ReadAllBytes(Asset("hop"))),false);
                Check(StickerInput.Transfer(data,out _).Single().Read().Extension==".gif","raw GIF");
                var remaining=lib.Builtins.Skip(23).Select(x=>x.FileName).ToArray();
                var drop=new DataObject();drop.SetFileDropList(new System.Collections.Specialized.StringCollection {remaining[0],remaining[1]});
                await chooser.Receive(drop);
                await chooser.Receive(drop);
                var png=new DataObject();png.SetData("PNG",new MemoryStream(File.ReadAllBytes(remaining[2])),false);
                await chooser.Receive(png);
                Check(chooser.GridView.SelectedItems.Count==3,"accumulated, selected, deduped");
                var bitmap=new DataObject();bitmap.SetImage(Library.Read(remaining[0],100));
                Check(StickerInput.Transfer(bitmap,out var flat).Single().Read().Extension==".png"&&flat,"bitmap fallback");
                await Task.Delay(140);
                Shot(chooser,Path.Combine(output,"qq-clipboard.png"));
                var selected=chooser.GridView.SelectedItems.Cast<ImportTile>().Select(i=>i.Input).ToArray();
                await chooser.RefreshAccounts(true);
                Check(chooser.GridView.SelectedItems.Count==3,"clipboard retained across rescan");
                chooser.Close();
                var dialog=new ImportWindow(ImportFrom.Clipboard,lib){Owner=picker};
                Exception? dialogError=null;
                dialog.Loaded+=async (_,_)=>{
                    try{
                        await dialog.Add(selected,true);
                        Check(dialog.Confirm.IsEnabled && dialog.Auto,"confirmation ready");
                        dialog.Confirm.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    }catch(Exception ex){dialogError=ex;dialog.Close();}
                };
                var accepted=dialog.ShowDialog();
                if(dialogError!=null)throw dialogError;
                Check(accepted==true && dialog.Confirmed.Length==3,"confirmed by button");
                await picker.ImportInputs(dialog.Confirmed,dialog.Auto);
                await picker.recognition.Completion;
                Check(calls==3&&lib.All.Count(x=>x.Info!=null)==3,"tagging only confirmed");
                picker.Hide();
                Log("Changed files skipped, unreadable cache, file drop, repeat paste, raw GIF, PNG, bitmap, tagging selection OK");
                await TestAccounts(picker,lib,active,q,roots,output,Log);
                StickerAccount.TestLogin=null;
                if(countLocal){
                    await Task.Run(()=>{
                        var matches=StickerSources.DiscoverQQ();
                        Log($"QQ local folders: {matches.Count}");
                        var known=new List<string>();
                        foreach(var folder in matches){
                            var times=folder.Images(default).Select(x=>File.GetCreationTimeUtc(x.FileName!)).ToArray();
                            Check(times.SequenceEqual(times.OrderByDescending(x=>x)),"QQ local order");
                            Log("local QQ newest first checked: "+times.Length);
                            var result=ImportBatch.Scan(folder.Images(default),known,default);
                            Log($"QQ local available {result.Tiles.Count}, animated {result.Tiles.Count(c=>c.Animated)}, duplicate {result.Duplicates}, unreadable {result.Skipped}");
                            known.AddRange(result.Tiles.Select(t=>t.Input.Expected!));
                        }
                    });
                }
                Log("PASS");status=0;
            }catch(Exception ex){Log(ex.ToString());}
            finally{StickerAccount.TestLogin=null;app.Shutdown();}
        });
        app.Run();return status;
    }
}
#endif
