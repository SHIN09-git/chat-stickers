#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace ChatStickers;
internal static partial class Test {
    static async Task ExerciseConsent(string assets,string output,Action<string> log){
        static void Click(ButtonBase b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        string home=Path.Combine(output,Guid.NewGuid().ToString("N"));
        string prefs=Path.Combine(home,"picker.json"),queue=Path.Combine(home,"queue.json");
        var original=new Library(assets,home);
        var icon=Path.Combine(assets,"sticker.png");
        original.Import(new[]{icon});
        original.Refresh();
        var id=original.All.Single().Id;
        TagStore.WriteJson(prefs,new {Paste=false,Items=new[]{id},Automatic=true});
        TagStore.WriteJson(queue,new[]{id});

        var lib=new Library(assets,home);
        Check(!lib.AllowReplies && !lib.Paste && lib.Recent.Single()==id,"legacy migration");
        var started=new TaskCompletionSource<bool>();
        var finish=new TaskCompletionSource<bool>();
        int calls=0;
        var demo=new Caption("好","同意",new[]{"开心"},new[]{"赞成"},new[]{"好的"});
        var q=new Recognition(lib,async (cards,token)=>{
            if(++calls==1){
                started.SetResult(true);
                await finish.Task; // simulate a late result after cancellation
            }
            return cards.ToDictionary(c=>c.Id,c=>demo);
        });
        var w=new Picker(lib,q){ShowActivated=false,Topmost=false,ShowInTaskbar=false,Bench=true};
        w.Launcher.Stop();w.Open(false);
        q.Start();q.Fill();q.Enqueue(new[]{id});
        Check(!q.Active && q.Remaining==0 && calls==0 && !w.Retry.IsVisible,"disabled queue");
        foreach(var source in Enum.GetValues<ImportFrom>()){
            var preview=new ImportWindow(source,lib);
            Check(!preview.Auto && preview.Recognize.Visibility==Visibility.Collapsed,"default import");
            preview.Close();
        }
        Click(w.AutoTags);
        Check(w.ConsentLayer.IsVisible && w.ConsentNote.Text.Contains("1 张") && !lib.AllowReplies,"pending consent");
        await Task.Delay(80);
        Shot(w,Path.Combine(output,"consent.png"));
        Click(w.CancelConsent);
        Check(!w.ConsentLayer.IsVisible && w.AutoTags.IsChecked==false && calls==0,"cancel consent");
        Click(w.AutoTags);w.Hide();w.Open(false);
        Check(!w.ConsentLayer.IsVisible && !lib.AllowReplies,"dismiss consent");
        Directory.CreateDirectory(prefs+".tmp");
        Click(w.AutoTags);Click(w.ConfirmConsent);
        Check(!lib.AllowReplies && !q.Active && calls==0,"fail closed on settings error");
        Directory.Delete(prefs+".tmp");

        Click(w.AutoTags);Click(w.ConfirmConsent);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(q.Active && new Library(assets,home).AllowReplies,"opt in persisted before recognition");
        Click(w.AutoTags);
        finish.SetResult(true);
        await q.Completion;
        Check(!lib.AllowReplies && !new Library(assets,home).AllowReplies && q.Remaining==0 &&
              lib.All.Single().Info==null && File.ReadAllText(queue)=="[]","stop and discard late result");
        Click(w.AutoTags);Click(w.ConfirmConsent);await q.Completion;
        Check(lib.All.Single().Info!=null && calls==2 && w.AutoTags.IsChecked==true,"backfill");
        var next=Path.Combine(home,"next.png");
        Motion.SavePng(Library.Read(icon,64),next);
        await w.ImportAsync(new[]{next});await q.Completion;
        Check(lib.All.Count(c=>c.Info!=null)==2 && calls==3,"auto tag new import");
        var skipped=Path.Combine(home,"skipped.png");
        Motion.SavePng(Library.Read(icon,36),skipped);
        await w.ImportInputs(new[]{StickerInput.File(skipped)},false);
        Check(lib.All.Count==3 && calls==3 && w.Retry.IsVisible,"skip this import");
        Shot(w,Path.Combine(output,"enabled.png"));
        Click(w.Retry);await q.Completion;
        Check(calls==4 && lib.All.All(c=>c.Info!=null),"fill only missing");
        Directory.CreateDirectory(prefs+".tmp");
        Click(w.AutoTags);
        Check(w.AutoTags.IsChecked==true && new Library(assets,home).AllowReplies &&
              w.Status.Text.Contains("关闭失败"),"show failed save when disabling");
        Directory.Delete(prefs+".tmp");
        Click(w.AutoTags);
        var local=new Library(assets,home);
        Check(!local.AllowReplies && local.All.Count(c=>c.Info!=null)==3 && !w.Retry.IsVisible,"retain tags");
        var last=Path.Combine(home,"local.png");
        Motion.SavePng(Library.Read(icon,24),last);
        await w.ImportInputs(new[]{StickerInput.File(last)},true);
        Check(calls==4 && !q.Active && lib.All.Count==4 && !w.Retry.IsVisible,"stale import flag");
        w.Hide();
        log("PASS: legacy settings, queue, local imports, consent, cancel, persistence, late result, backfill, skip, disable");
    }
}
#endif
