using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;

namespace ChatStickers;

internal sealed partial class Library {
    readonly HashSet<string> hidden=new(StringComparer.Ordinal);
    string HiddenFile=>Path.Combine(Home,"hidden.json");
    internal int HiddenCount=>Builtins.Count(c=>hidden.Contains(c.Id));
    void LoadHidden(){
        if(ReadOrder<string[]>(HiddenFile) is { } ids)hidden.UnionWith(ids);
    }
    internal void RestoreBuiltins(){
        TagStore.WriteJson(HiddenFile,Array.Empty<string>());
        hidden.Clear();
        Refresh();
    }
    internal sealed record Removal(HashSet<string> Removed,int Failed,bool MetadataError);

    static bool PlainDirectory(string dir)=>!File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint);
    static void Recycle(string path)=>FileSystem.DeleteFile(path,UIOption.OnlyErrorDialogs,
        RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);

    // Only the plugin's own, unchanged, content-addressed copy can go to the shell.
    bool RecycleCopy(Card card,Action<string> recycle){
        try{
            var file=new FileInfo(card.FileName);
            if(!string.Equals(file.DirectoryName,Path.GetFullPath(UserFiles),StringComparison.OrdinalIgnoreCase) ||
               !PlainDirectory(Home)||!PlainDirectory(UserFiles)||!card.Id.StartsWith("u-",StringComparison.Ordinal) ||
               !Path.GetFileNameWithoutExtension(file.Name).EndsWith("--"+card.Id[2..],StringComparison.OrdinalIgnoreCase) ||
               StickerInput.File(file.FullName).Read().Id!=card.Id)return false;
            recycle(file.FullName);
            file.Refresh();
            return !file.Exists;
        }catch(Exception ex)when(ex is not OutOfMemoryException){return false;}
    }

    // Shell operations can wait on the filesystem. Never block mouse input or the UI dispatcher.
    internal async Task<Removal> RemoveAsync(IEnumerable<Card> selection,Recognition queue,Action<string>? recycle=null){
        var chosen=selection.Distinct().ToArray();
        var current=All.ToHashSet();
        var bundled=Builtins.ToHashSet();
        var copies=chosen.Where(c=>current.Contains(c)&&c.Group=="我的").ToArray();
        var defaults=chosen.Where(c=>current.Contains(c)&&bundled.Contains(c)).ToArray();
        var removed=await Task.Run(()=>copies.Where(c=>RecycleCopy(c,recycle??Recycle)).Select(c=>c.Id).ToHashSet());
        bool metadataError=false;
        void Update(Action action){
            try{action();}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){metadataError=true;}
        }
        if(defaults.Length>0){
            var ids=defaults.Select(c=>c.Id).ToArray();
            Update(()=>{
                TagStore.WriteJson(HiddenFile,hidden.Union(ids).ToArray());
                hidden.UnionWith(ids);removed.UnionWith(ids);
            });
        }
        if(removed.Count>0){
            if(!queue.Forget(removed))metadataError=true;
            // Discard only generated sidecars for copies that actually left the library.
            foreach(var card in copies.Where(c=>removed.Contains(c.Id))){
                Store.Evict(card.Id);
                void Clean(string path)=>Update(()=>{
                    if(File.Exists(path)&&PlainDirectory(Path.GetDirectoryName(path)!) &&
                       !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))File.Delete(path);
                });
                Clean(Path.Combine(Home,"tags",card.Id+".json"));
                Clean(Motion.Poster(Home,card.Id,true));
                Clean(Motion.Poster(Home,card.Id,false));
            }
            if(Recent.RemoveAll(removed.Contains)>0)Update(()=>Save());
            var reactions=Path.Combine(Home,"reactions.json");
            if(ReadOrder<string[]>(reactions) is { } seen && seen.Any(removed.Contains))
                Update(()=>TagStore.WriteJson(reactions,seen.Where(id=>!removed.Contains(id)).ToArray()));
            if(ReadOrder<string[]>(AdditionsPath) is { } added && added.Any(removed.Contains))
                Update(()=>TagStore.WriteJson(AdditionsPath,added.Where(id=>!removed.Contains(id)).ToArray()));
            if(arrangement.Manual.Any(removed.Contains)){
                var rest=arrangement.Manual.Where(id=>!removed.Contains(id)).ToArray();
                var mode=rest.Length==0&&Order==StickerOrder.Manual?StickerOrder.Newest:Order;
                Update(()=>StoreOrder(new Arrangement(mode,rest)));
            }
            Refresh();
        }
        return new Removal(removed,chosen.Length-removed.Count,metadataError);
    }
}
