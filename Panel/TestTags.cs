#if DEBUG
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;

namespace ChatStickers;
internal static partial class Test {
    static void ExercisePacking(){
        var rng=new Random(405);
        for(int n=1;n<=Recognition.BatchSize;n++){
            var input=Enumerable.Range(1,n).Select(i=>new StickerSheet.Tile(i,rng.Next(1,477),rng.Next(1,321),i%3==0)).ToArray();
            var cells=StickerSheet.Layout(input);
            Check(cells.Length==n && cells.OrderBy(c=>c.Tile.Source).Select(c=>c.Tile).SequenceEqual(input),"lost tile");
            Check(cells.SequenceEqual(StickerSheet.Layout(input)),"non-deterministic placement");
            for(int i=0;i<n;i++){
                var a=cells[i];
                Check(a.Number==i+1 && a.X>=0 && a.Y>=0 && a.X+a.Tile.Pitch<=1440 && a.Y+a.Tile.Rise<=1344,"invalid tile position");
                foreach(var b in cells.Take(i).Where(b=>b.Page==a.Page)){
                    Check(b.X+b.Tile.Pitch<=a.X||b.Y+b.Tile.Rise<=a.Y||a.X+a.Tile.Pitch<=b.X||a.Y+a.Tile.Rise<=b.Y,"overlap");
                }
            }
        }
        var sample=new[]{
            new StickerSheet.Tile(1,80,48,true),new StickerSheet.Tile(2,320,300,false),
            new StickerSheet.Tile(3,120,110,true),new StickerSheet.Tile(4,200,200,false)};
        var sheet=new StickerSheet.Sheet(new List<string>(),StickerSheet.Layout(sample));
        var cards=sample.Select(t=>new Card(t.Source.ToString(),"Test","我的","","example.png"){Animated=t.Animated}).ToArray();
        var order=sheet.InDisplayOrder(cards);
        Check(order[0].Id=="2" && sheet.MovingNumbers().All(n=>order[n-1].Animated) && sheet.MovingNumbers().Length==2,"animation remap");
        var raw=System.Text.Json.JsonSerializer.Serialize(new{items=sheet.Cells.Reverse().Select(c=>$"{c.Number}|{c.Tile.Source}|测试|开心|放假 休息|举手")});
        var decoded=Vision.Parse(raw,order);
        Check(cards.All(c=>decoded[c.Id].text==c.Id),"wrong caption on reordered tile");
        using var pattern=new SkiaSharp.SKBitmap(224,200);
        pattern.Erase(SkiaSharp.SKColors.White);
        Check(PreviewDetail.Limit(pattern,false)==108,"simple icon");
        for(int y=16;y<24;y++)for(int x=0;x<224;x++)if(x%4<2)pattern.SetPixel(x,y,SkiaSharp.SKColors.Black);
        Check(PreviewDetail.Limit(pattern,false)==224,"fine strokes should survive");
        using var animation=new SkiaSharp.SKBitmap(476,316);
        animation.Erase(SkiaSharp.SKColors.White);
        animation.SetPixel(28,40,SkiaSharp.SKColors.Black);
        int subtle=PreviewDetail.Limit(animation,true);
        using var canvas=new SkiaSharp.SKCanvas(animation);
        using var fill=new SkiaSharp.SKPaint{Color=SkiaSharp.SKColors.Black};
        canvas.DrawRect(160,0,156,316,fill);canvas.Flush();
        Check(subtle>PreviewDetail.Limit(animation,true),"subtle motion should get more pixels");
    }
    static async Task ExerciseQueue(string assets,string dir,Action<string> log){
        ExercisePacking();
        var lib=new Library(assets,dir);
        lib.AllowReplies=false;
        lib.Save();
        var fixtures=lib.Builtins.Take(23).Select(x=>x.FileName).ToArray();
        lib.Import(fixtures);
        // Add unique fixture IDs to cross a whole batch in the offline queue test.
        int total=Recognition.BatchSize+3;
        for(int i=fixtures.Length;i<total;i++){
            File.Copy(fixtures[2],Path.Combine(lib.UserFiles,$"extra--{i:x16}.png"));
        }
        lib.Refresh();
        var ids=lib.All.Where(x=>x.Group=="我的").Select(c=>c.Id).ToArray();
        int calls=0;
        var sizes=new List<int>();
        var demo=new Caption("喵","喵喵",new[]{"困"},new[]{"想睡觉"},new[]{"晚安"});
        Task<Dictionary<string,Caption>> Mock(Card[] cards,System.Threading.CancellationToken ct){
            sizes.Add(cards.Length);
            if(++calls==1)throw new TagException("网络连接中断");
            return Task.FromResult(cards.ToDictionary(c=>c.Id,c=>demo));
        }
        var q=new Recognition(lib,Mock);
        q.Enqueue(ids);
        Check(calls==0&&q.Remaining==0,"disable switch");
        lib.AllowReplies=true;lib.Save();
        q.Enqueue(ids);await q.Completion;
        Check(q.Remaining==total&&q.Error=="网络连接中断","failure saved");
        var reopened=new Library(assets,dir);
        var resume=new Recognition(reopened,Mock);
        resume.Start();await resume.Completion;
        Check(resume.Remaining==0 && resume.Done==total && sizes.SequenceEqual(new[]{Recognition.BatchSize,Recognition.BatchSize,3}),"resume across batches");
        Check(reopened.Filter("我的","晚安 睡觉").Count()==total,"multi keyword");
        resume.Enqueue(ids);await resume.Completion;
        Check(calls==3,"no duplicate work");
        var sample=lib.All.Where(c=>c.Group=="我的").Take(2).ToArray();
        var bad=System.Text.Json.JsonSerializer.Serialize(new {items=new[]{
            "1|a|x|a|b c|d","1|b|y|a|b c|d","2|d|z|a|b c|d","77|e|z|a|b c|d","invalid"
        }});
        var map=Vision.Parse(bad,sample);
        Check(map.Count==1&&map[sample[1].Id].text=="d","duplicate model index rejected");
        var row=Caption.ReadRow("4|A|B|笑到流泪|开心|听笑话 看喜剧|大笑、笑哭",out var index);
        Check(row!=null&&index==4&&row.text=="A|B"&&row.scenes.Length==2&&row.tags.Length==2,"roundtrip wire format");
        Check(Caption.ReadRow("1||点头|高兴|同意 赞许|点头",out _)?.text=="","empty text");
        Check(Caption.ReadRow("1|a|b|c",out _)==null&&Caption.ReadRow("2|无效||a|b|c",out _)==null,"reject malformed entries");
        var pages=Directory.CreateDirectory(Path.Combine(dir,"sheets")).FullName;
        var source=lib.Filter("我的","").First(c=>c.Animated);
        var first=Path.Combine(pages,"1.png");
        Check(Vision.Prepare(source,first),"prepare contact sheet");
        var single=StickerSheet.Pack(pages,1,new List<int>{1});
        Check(single.Files.Count==1 && Library.Read(single.Files[0],0).PixelWidth>=Library.Read(first,0).PixelWidth,"small import keeps the full contact sheet");
        // Force multiple pages with a dense fixture, independent of the built-in artwork.
        using(var full=new SkiaSharp.SKBitmap(320,320)){
            full.Erase(SkiaSharp.SKColors.White);
            for(int y=12;y<20;y++)for(int x=0;x<320;x++)if(x%4<2)full.SetPixel(x,y,SkiaSharp.SKColors.Black);
            using var data=full.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
            using var stream=File.Create(first);
            data.SaveTo(stream);
        }
        for(int i=2;i<=Recognition.BatchSize;i++)File.Copy(first,Path.Combine(pages,i+".png"));
        var many=StickerSheet.Pack(pages,Recognition.BatchSize,new List<int>());
        Check(many.Files.Count>1 && many.Cells.Select(c=>c.Number).SequenceEqual(Enumerable.Range(1,Recognition.BatchSize)),"bounded sheet paging");
        foreach(var path in many.Files){
            var img=Library.Read(path,0);
            Check(img.PixelWidth<=1440&&img.PixelHeight<=1344,"oversized sheet");
        }
        log("disabled import, failed batch, restart, queue split, dedup, search, compact answers, adaptive resolution, animation mapping, no overlap, page bounds OK");
    }
    public static int Tags(Application app,string assets,string output){
        var report=Path.Combine(output,"tag-test.txt");
        void Log(string s)=>File.AppendAllText(report,s+Environment.NewLine);
        var home=Path.Combine(output,"tag-fixture");
        File.WriteAllText(report,"");
        int result=1;
        app.Dispatcher.InvokeAsync(async ()=>{
            try{
                var lib=new Library(assets,home){AllowReplies=true};lib.Save();
                var testSet=new[]{"tired","melon","hug","side","fire","shield"};
                var names=testSet.Select((id,i)=>{
                    var path=Path.Combine(home,"batch-"+(i+1)+".png");
                    File.Copy(Path.Combine(assets,"pack",id+".png"),path,true);
                    return path;
                }).ToArray();
                var added=lib.Import(names.Concat(names.Take(1)).ToArray());
                Log("test imports "+added);
                var engine=new Recognition(lib);
                engine.Updated+=()=>Log($"active {engine.Active} done {engine.Done} pending {engine.Remaining} failed {engine.Failed} {engine.Error}");
                engine.Fill();await engine.Completion;
                var after=new Library(assets,home);
                foreach(var item in after.Filter("我的",""))Log(item.Title+" "+item.Info?.SearchText);
                Check(after.Filter("我的","").Count(x=>x.Title.StartsWith("batch-")&&x.Info!=null)==6,"6 real tags");
                var term=after.Filter("我的","").Single(x=>x.Title=="batch-3").Info!.meaning.Split(' ')[0];
                Check(term.Length>0 && after.Filter("我的",term).Any(x=>x.Title=="batch-3"),"caption search");
                Log("real recognition OK");
                var view=new Picker(after);
                view.Open(false);
                await Task.Delay(220);
                var extra=new[]{"what","oops","clap"}.Select(id=>Path.Combine(assets,"pack",id+".png")).ToArray();
                await view.ImportAsync(extra);
                await Task.Delay(180);
                if(view.recognition.Active)Shot(view,Path.Combine(output,"tag-progress.png"));
                Log("Import hook: "+view.Status.Text);
                await view.recognition.Completion;
                Log("Import status: "+view.Status.Text);
                view.Search.Text=term;
                await Task.Delay(150);
                Shot(view,Path.Combine(output,"tag-search.png"));
                Check(view.Cards.Items.OfType<Card>().Any(x=>x.Title=="batch-3"),"search via UI");
                var container=(ListBoxItem)view.Cards.ItemContainerGenerator.ContainerFromIndex(0);
                Check(container.ToolTip==null && !ToolTipService.GetIsEnabled(container),"caption popup disabled");
                view.Search.Clear();
                await Task.Delay(120);
                Shot(view,Path.Combine(output,"tag-result.png"));
                view.Hide();
                var reloaded=new Library(assets,home);
                Check(reloaded.All.Count(x=>x.Info!=null)==9,"import -> save -> restart");
                Log("import, panel search, recognition, reload OK");
                await ExerciseQueue(assets,Path.Combine(output,"offline-"+Guid.NewGuid().ToString("N")[..6]),Log);
                result=0;
            }catch(Exception ex){Log(ex.ToString());}
            finally{app.Shutdown();}
        });
        app.Run();return result;
    }
}
#endif
