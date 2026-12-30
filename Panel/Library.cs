using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace ChatStickers;

// Expand complete query terms only. No stemming or recursive expansion of a caption.
internal readonly record struct SearchTerm(string Word,string[]? Alternatives);

internal static class Synonyms {
    public static Dictionary<string,string[]> Load(string assets){
        var map=new Dictionary<string,string[]>(StringComparer.Ordinal);
        try{
            foreach(var line in File.ReadAllLines(Path.Combine(assets,"synonyms.txt"))){
                var words=line.ToUpperInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if(words.Length<2)continue;
                foreach(var w in words)map[w]=words.Where(other=>other!=w).ToArray();
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        return map;
    }
}

internal sealed class Card(string id,string title,string group,string tags,string fileName) : System.ComponentModel.INotifyPropertyChanged {
    public string Id {get;}=id;
    public string Title {get;}=title;
    public string Group {get;}=group;
    public string Tags {get;}=tags;
    public string FileName {get;}=fileName;
    public override string ToString()=>Title;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public Caption? Info {get;private set;}
    public bool Animated {get;init;}
    public string? Cover {get;init;}
    public string Format=>Path.GetExtension(FileName).TrimStart('.').ToUpperInvariant();
    public void SetInfo(Caption? value){
        Info=value;searchText=null;
    }
    // Keep the viewport and nearby rows hot without pinning every image ever visited.
    private static readonly Card?[] thumbnails=new Card?[80];
    private static int cursor;
    private BitmapSource? cache;
    public BitmapSource Image {
        get{
            if(cache!=null)return cache;
            var image=Library.Read(Cover??FileName,144);
            if(thumbnails[cursor] is { } old)old.cache=null;
            thumbnails[cursor]=this;cursor=(cursor+1)%thumbnails.Length;
            return cache=image;
        }
    }
    private BitmapSource? playing;
    public BitmapSource Display=>playing??Image;
    public void ShowFrame(BitmapSource? frame){playing=frame;PropertyChanged?.Invoke(this,new(nameof(Display)));}
    string? searchText;
    internal bool Matches(SearchTerm[] terms,out bool exact){
        exact=true;
        var text=searchText??=(Title+" "+Id+" "+Group+" "+Tags+" "+Format+(Animated?" 动图 动画 ":" ")+Info?.SearchText).ToUpperInvariant();
        foreach(var term in terms){
            if(text.Contains(term.Word,StringComparison.Ordinal))continue;
            if(term.Alternatives==null)return false;
            bool found=false;
            foreach(var alt in term.Alternatives){
                if(text.Contains(alt,StringComparison.Ordinal)){found=true;break;}
            }
            if(!found)return false;
            exact=false;
        }
        return true;
    }
}

internal sealed partial class Library {
    private record Item(string id,string title,string group,string tags,string? ext);
    public string UserFiles { get; }
    public string Assets { get; }
    private readonly string history;
    readonly Dictionary<string,string[]> synonyms;
    public List<Card> Builtins {get;}=new();
    public List<Card> All {get;private set;}=new();
    public List<string> Recent {get;}=new();
    public bool Paste=true;
    // The old Automatic setting was on by default. Only a new, explicit opt-in enables replies.
    public bool AllowReplies;
    internal readonly TagStore Store;
    internal readonly string Home;
    public Library(string assets,string home){
        Assets=assets;Home=home;Store=new TagStore(home);
        synonyms=Synonyms.Load(assets);
        UserFiles=Path.GetFullPath(Path.Combine(home,"library"));
        history=Path.Combine(home,"picker.json");
        LoadOrder();
        LoadHidden();
        if(File.Exists(history)){
            try{
                var settings=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(history));
                if(settings?.Items!=null){Recent.AddRange(settings.Items.Take(32));Paste=settings.Paste;AllowReplies=settings.AllowReplies;}
            } catch(Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) {}
        }
        var catalog=Path.Combine(Assets,"catalog.json");
        var items=File.Exists(catalog)?JsonSerializer.Deserialize<Item[]>(File.ReadAllText(catalog)):null;
        foreach(var x in items??Array.Empty<Item>()){
            var file=Path.Combine(Assets,"pack",x.id+"."+(x.ext??"png"));
            if(File.Exists(file))Builtins.Add(new Card(x.id,x.title,x.group,x.tags,file){Animated=Motion.Supported(file)});
        }
        Refresh();
    }
    DateTime directoryStamp;
    long lastScan;
    internal bool FolderUnavailable {get;private set;}
    internal void RefreshIfChanged(){
        // Re-scan periodically even on volumes with coarse timestamps. Retry after an access error.
        if(!FolderUnavailable && Environment.TickCount64-lastScan<60000){
            try{if(Directory.GetLastWriteTimeUtc(UserFiles)==directoryStamp)return;}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        }
        Refresh();
    }
    public void Refresh(){
        FileInfo[] files;
        try{
            var folder=Directory.CreateDirectory(UserFiles);
            directoryStamp=folder.LastWriteTimeUtc;
            files=folder.GetFiles();
            FolderUnavailable=false;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            // Do not replace a conflicting file or show stale thumbnails.
            files=Array.Empty<FileInfo>();
            FolderUnavailable=true;
        }
        lastScan=Environment.TickCount64;
        All=new();
        foreach(var f in files.OrderByDescending(x=>x.CreationTimeUtc).ThenBy(x=>x.Name,StringComparer.Ordinal)){
            var m=Regex.Match(f.Name,@"^(.+)--([a-f0-9]{16})\.(png|jpe?g|gif|webp)$",RegexOptions.IgnoreCase);
            if(!m.Success||f.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
            string id="u-"+m.Groups[2].Value.ToLowerInvariant();
            string? cover=null;
            bool animated=false;
            if(Motion.Supported(f.Name)){
                var still=Motion.Poster(Home,id,false);
                var anim=Motion.Poster(Home,id,true);
                if(!File.Exists(still)&&!File.Exists(anim)){
                    try{Motion.Index(Home,f.FullName,id);}catch(Exception){continue;}
                }
                animated=File.Exists(anim);
                cover=animated?anim:still;
            }
            var card=new Card(id,m.Groups[1].Value,"我的","导入",f.FullName){Animated=animated,Cover=cover};
            card.SetInfo(Store.Get(card.Id));
            All.Add(card);
        }
        RestoreAdditions();
        All.AddRange(Builtins.Where(c=>!hidden.Contains(c.Id)));
        ordered=null;
    }
    public IEnumerable<Card> Filter(string group,string q){
        IEnumerable<Card> result=group switch{
            "全部"=>InOrder(),
            "最近"=>Recent.Join(All,x=>x,x=>x.Id,(_,card)=>card),
            _=>InOrder().Where(c=>c.Group==group)
        };
        if(string.IsNullOrWhiteSpace(q))return result;
        var terms=q.ToUpperInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)
            .Select(w=>new SearchTerm(w,synonyms.GetValueOrDefault(w))).ToArray();
        return Search(result,terms);
    }
    static IEnumerable<Card> Search(IEnumerable<Card> cards,SearchTerm[] terms){
        List<Card>? related=null;
        foreach(var c in cards){
            if(!c.Matches(terms,out bool exact))continue;
            if(exact)yield return c;
            else (related??=new List<Card>()).Add(c);
        }
        if(related!=null)foreach(var c in related)yield return c;
    }
    record Prefs(bool Paste,List<string> Items,bool AllowReplies=false);
    public void Save(string? id=null){
        if(id!=null){Recent.Remove(id);Recent.Insert(0,id);if(Recent.Count>32)Recent.RemoveAt(32);}
        File.WriteAllText(history+".tmp",JsonSerializer.Serialize(new Prefs(Paste,Recent,AllowReplies)));
        File.Move(history+".tmp",history,true);
    }
    public static BitmapSource Read(string path,int width){
        if(Motion.Supported(path)){
            using var media=new Motion(path);return media.Frame(0,width);
        }
        using var s=File.OpenRead(path);
        return Read(s,width);
    }
    internal static BitmapSource Read(Stream s,int width){
        var decoder=BitmapDecoder.Create(s,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        if(decoder is not (PngBitmapDecoder or JpegBitmapDecoder))throw new InvalidDataException("仅支持 PNG、JPEG、GIF、WebP");
        var frame=decoder.Frames[0];
        if((long)frame.PixelHeight*frame.PixelWidth>20000000||frame.PixelWidth>12000||frame.PixelHeight>12000)
            throw new InvalidDataException("图片尺寸过大");
        s.Position=0;
        BitmapImage data=new();data.BeginInit();data.CacheOption=BitmapCacheOption.OnLoad;data.StreamSource=s;
        if(width>0&&Math.Max(frame.PixelWidth,frame.PixelHeight)>width){
            if(frame.PixelWidth>=frame.PixelHeight)data.DecodePixelWidth=width;else data.DecodePixelHeight=width;
        }
        data.EndInit();data.Freeze();return data;
    }
    public (int added,int duplicates,int skipped) Import(string[] paths){
        var result=CopyFiles(paths,All.Select(c=>c.Id).ToArray());Refresh();
        return (result.ids.Count,result.duplicates,result.skipped);
    }
    public (List<string> ids,int duplicates,int skipped,int denied) CopyFiles(string[] paths,string[] existing)=>
        CopyInputs(paths.Select(StickerInput.File),existing);
    internal (List<string> ids,int duplicates,int skipped,int denied) CopyInputs(IEnumerable<StickerInput> inputs,string[] existing,StickerAccount? account=null){
        var access=new ImportAccess(account);
        var ids=new List<string>();
        int duplicates=0,skipped=0,denied=0;
        var known=existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        DateTime lastCreated=DateTime.MinValue;
        foreach(var input in inputs) {
            try{
                if(!access.Allows(input)){denied++;skipped++;continue;}
                var data=input.Read();
                if(known.Contains(data.Id)){duplicates++;continue;}
                if(input.Expected==data.Id&&input.ValidatedPreview!=null){
                    if(data.Media)Motion.Index(Home,input.ValidatedPreview,data.Id,input.WasAnimated);
                }else if(data.Media){
                    using var motion=new Motion(data.Bytes,data.Extension);
                    Motion.Index(Home,motion,data.Id);
                }else{
                    using var stream=new MemoryStream(data.Bytes,false);
                    Read(stream,220);
                }
                var title=string.IsNullOrWhiteSpace(input.Title)?"表情":input.Title;
                if(title.Length>60)title=title[..60];
                var destination=Path.Combine(UserFiles,title+"--"+data.Id[2..]+data.Extension);
                var tmp=Path.Combine(Home,Guid.NewGuid().ToString("N")+".tmp");
                try{
                    File.WriteAllBytes(tmp,data.Bytes);
                    // Consecutive copies can share a timestamp. Keep their order across library reloads.
                    var created=File.GetCreationTimeUtc(tmp);
                    if(created<=lastCreated){
                        created=lastCreated.AddTicks(1);
                        File.SetCreationTimeUtc(tmp,created);
                    }
                    lastCreated=created;
                    File.Move(tmp,destination,false);
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
                ids.Add(data.Id);known.Add(data.Id);
            }catch(Exception){skipped++;}
        }
        if(ids.Count>0)RecordAdditions(ids,existing);
        return(ids,duplicates,skipped,denied);
    }
}
