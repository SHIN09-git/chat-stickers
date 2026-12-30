using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ChatStickers;

internal enum StickerOrder { Newest, Oldest, Manual }

internal sealed partial class Library {
    // Import history, manual arrangement and recently used are three independent orders.
    // Only IDs are stored here. Prior installations have only file creation times.
    string AdditionsPath=>Path.Combine(Home,"added.json");
    string OrderPath=>Path.Combine(Home,"order.json");
    record Arrangement(StickerOrder Mode,string[] Manual);
    Arrangement arrangement=new(StickerOrder.Newest,Array.Empty<string>());
    List<Card>? ordered;
    internal StickerOrder Order=>arrangement.Mode;
    internal bool HasManual=>arrangement.Manual.Length>0;

    static T? ReadOrder<T>(string file) where T:class {
        try{return File.Exists(file)?JsonSerializer.Deserialize<T>(File.ReadAllBytes(file)):null;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    void LoadOrder(){
        var saved=ReadOrder<Arrangement>(OrderPath);
        if(saved?.Manual!=null && Enum.IsDefined(saved.Mode))arrangement=saved;
    }
    void RecordAdditions(List<string> added,string[] existing){
        // The import worker gets a snapshot of All, independent of the chosen display order.
        var ids=added.AsEnumerable().Reverse().Concat(existing.Where(id=>id.StartsWith("u-",StringComparison.Ordinal))).Distinct();
        try{TagStore.WriteJson(AdditionsPath,ids.ToArray());}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            // Originals are already saved. Unlisted files still sort first by creation time.
        }
    }
    static List<Card> Ranked(IEnumerable<Card> cards,IEnumerable<string> ids){
        var rank=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var id in ids)if(!string.IsNullOrWhiteSpace(id))rank.TryAdd(id,rank.Count);
        return cards.OrderBy(c=>rank.GetValueOrDefault(c.Id,c.Group=="我的"?-1:int.MaxValue)).ToList();
    }
    void RestoreAdditions(){
        if(ReadOrder<string[]>(AdditionsPath) is {Length:>0} ids)All=Ranked(All,ids);
    }
    List<Card> InOrder()=>ordered??=Order switch{
        StickerOrder.Oldest=>All.Where(c=>c.Group=="我的").Reverse().Concat(All.Where(c=>c.Group!="我的")).ToList(),
        StickerOrder.Manual=>Ranked(All,arrangement.Manual),
        _=>All
    };
    internal void SelectOrder(StickerOrder mode){
        if(mode==Order)return;
        if(mode==StickerOrder.Manual&&!HasManual)throw new InvalidOperationException();
        StoreOrder(arrangement with{Mode=mode});
    }
    internal void ApplyArrangement(string group,IReadOnlyList<Card> draft){
        var current=InOrder();
        bool Included(Card c)=>group=="全部"||c.Group==group;
        var expected=current.Where(Included).ToHashSet();
        if(group=="最近" || draft.Count!=expected.Count || !expected.SetEquals(draft))
            throw new InvalidOperationException("表情库有变动，请重新排序");
        // Reordering a subset keeps the other categories in their original slots.
        int i=0;
        var ids=current.Select(c=>Included(c)?draft[i++].Id:c.Id).ToArray();
        StoreOrder(new Arrangement(StickerOrder.Manual,ids));
    }
    void StoreOrder(Arrangement next){
        TagStore.WriteJson(OrderPath,next);
        arrangement=next;
        ordered=null;
    }
}
