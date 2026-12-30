#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace ChatStickers;
internal static partial class Test {
    static async Task TestAccounts(Picker picker,Library lib,HashSet<string> active,List<StickerFolder> qq,
                                   string[] roots,string output,Action<string> log){
        static void Click(ButtonBase b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var first=qq[0].Account!;var second=qq[1].Account!;
        var sample=qq[0].Images(default).First();
        active.Clear();
        Check(StickerSources.FindQQAccounts(roots).Count==0,"no login");
        Check(!first.MatchesClient("Other","Tencent",System.Diagnostics.Process.GetCurrentProcess().SessionId)
            &&!first.MatchesClient("QQ","other",System.Diagnostics.Process.GetCurrentProcess().SessionId)
            &&!first.MatchesClient("QQ","Tencent",-2),"client and Windows session isolation");
        var locked=ImportBatch.Scan(new[]{sample},Array.Empty<string>(),default);
        Check(locked.Denied==1 && locked.Tiles.Count==0,"closed account cannot be previewed via direct file");
        Check(lib.CopyInputs(new[]{sample},Array.Empty<string>()).skipped==1,"closed account cache file blocked");
        Check(!StickerSources.FindQQAccounts(new[]{qq[0].Folder}).Any(),"manual client path must be active");
        var q=new ImportWindow(ImportFrom.QQ,lib){Owner=picker,TestFolders=qq};
        q.Show();await q.Start();
        var cache=new DataObject();
        cache.SetFileDropList(new System.Collections.Specialized.StringCollection{sample.FileName!});
        await q.Receive(cache);
        Check(!q.Confirm.IsEnabled&&!q.Paste.IsEnabled&&q.GridView.Items.Count==0&&q.ActiveDot.Visibility!=Visibility.Visible,"logged out");
        Shot(q,Path.Combine(output,"no-login.png"));
        active.Add(second.Home);
        await q.RefreshAccounts(false);
        Check(q.AccountName.Text==qq[1].Label && q.ActiveDot.IsVisible && !q.Arrow.IsVisible,"new active account");
        active.Add(first.Home);
        await q.RefreshAccounts(false);
        Check(q.Arrow.IsVisible&&q.AccountName.Text==qq[1].Label,"multiple logins keep current");
        await q.Switch(qq[0]);
        Check(q.AccountName.Text==qq[0].Label && q.GridView.SelectedItems.Count==0,"account switch");
        active.Remove(first.Home);
        await q.RefreshAccounts(false);
        Check(q.AccountName.Text==qq[1].Label&&!q.Arrow.IsVisible,"inactive login removed");
        q.Close();
        Check(StickerSources.FindQQAccounts(roots).Count==1,"one active account");
        Check(ImportBatch.Scan(new[]{sample},Array.Empty<string>(),default,second).Denied==1,"foreign cache excluded");
        log("Offline, multi-account discovery, switch, manual paths, and cross-account protection OK");

        var folder=Directory.CreateDirectory(Path.Combine(lib.Home,"opaque")).FullName;
        var invalid=Path.Combine(folder,"opaque-cache");
        File.WriteAllBytes(invalid,new byte[32]);
        var raw=File.ReadAllBytes(lib.Builtins.First(x=>x.FileName.EndsWith(".gif")).FileName);
        var combo=new DataObject();
        combo.SetFileDropList(new System.Collections.Specialized.StringCollection{invalid});
        combo.SetData("FileContents",new MemoryStream(raw),false);
        combo.SetImage(Library.Read(lib.Builtins[0].FileName,60));
        Check(StickerInput.Transfer(combo,out _).Single().Read().Bytes.SequenceEqual(raw),"invalid cache + virtual GIF");
        var clip=Desktop.GetClipboardSequenceNumber();
        var clean=new Library(lib.Assets,Path.Combine(lib.Home,"verified")){AllowReplies=false};
        var w=new ImportWindow(ImportFrom.QQ,clean){Owner=picker,TestFolders=new(){qq[1] with{Folder=folder}}};
        w.Show();await w.Start();
        await w.Receive(combo);
        Check(w.Confirm.IsEnabled&&w.SelectedInputs().Length==1,"confirmation ready");
        var pending=w.SelectedInputs();
        active.Remove(second.Home);
        Click(w.Confirm);
        for(int i=0;i<30&&w.GridView.Items.Count!=0;i++)await Task.Delay(25);
        Check(!w.Paste.IsEnabled&&w.Confirmed.Length==0&&w.GridView.Items.Count==0&&!w.Confirm.IsEnabled,"logout before confirm");
        Check(clean.CopyInputs(pending,Array.Empty<string>(),second).denied==1,"logout before write");
        w.Close();

        active.Add(second.Home);
        for(int round=0;round<2;round++){
            var inputs=new ImportWindow(ImportFrom.QQ,clean){Owner=picker,TestFolders=new(){qq[1] with{Folder=folder}}};
            Exception? error=null;
            inputs.Loaded+=async (_,_)=>{
                try{
                    await inputs.Start();
                    await inputs.Receive(combo);
                    if(round==0){
                        Check(inputs.SelectedInputs().Length==1,"reopened after logout");
                        Click(inputs.Confirm);
                    }else{
                        Check(!inputs.Confirm.IsEnabled&&inputs.GridView.Items.Count==0,"duplicate on second import");
                        inputs.Close();
                    }
                }catch(Exception e){error=e;inputs.Close();}
            };
            var ok=inputs.ShowDialog();
            if(error!=null)throw error;
            if(round==0){
                Check(ok==true&&inputs.ConfirmedAccount==second,"dialog account");
                var result=clean.CopyInputs(inputs.Confirmed,Array.Empty<string>(),inputs.ConfirmedAccount);
                clean.Refresh();
                var imported=clean.Filter("我的","").Single();
                Check(result.ids.Count==1&&imported.Animated&&File.ReadAllBytes(imported.FileName).SequenceEqual(raw),
                    "original GIF retained after login");
            }
        }
        Check(Desktop.GetClipboardSequenceNumber()==clip,"no clipboard write");
        foreach(var relative in new[]{@"business\emoticon\Persist\test.gif",@"FileStorage\CustomEmotion\test.gif"}){
            var privatePath=Path.Combine(lib.Home,"isolated",relative);
            Directory.CreateDirectory(Path.GetDirectoryName(privatePath)!);
            File.WriteAllBytes(privatePath,raw);
            var denied=ImportBatch.Scan(new[]{StickerInput.File(privatePath)},Array.Empty<string>(),default);
            Check(denied.Denied==1&&denied.Tiles.Count==0,"unsupported client cache excluded");
        }
        log("Virtual GIF, logout at confirm and at write, reopen, repeated import, original bytes and cache guards OK");
    }
}
#endif
