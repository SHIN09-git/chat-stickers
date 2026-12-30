using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ChatStickers;

// Keep the pointer and tray state in AppData, never in the plugin cache.
internal sealed class LibraryLocation(string root) {
    internal readonly string Default=Path.GetFullPath(root);
    const string Name="ChatStickers-Windows", Marker=".chat-stickers-windows-v1";
    static readonly string[] Metadata={"picker.json","added.json","order.json","hidden.json","reactions.json"};
    string Pointer=>Path.Combine(Default,"location.json");
    internal bool Custom=>File.Exists(Pointer);
    static bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static void Plain(string path){
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("图库不能使用链接。");
    }
    static void Check(string dir){
        if(!Path.IsPathFullyQualified(dir)||!Same(Path.GetFileName(dir),Name))throw new IOException();
        Plain(dir);
        var marker=Path.Combine(dir,Marker);
        Plain(marker);
        if(File.ReadAllText(marker)!="1"||!Directory.Exists(Path.Combine(dir,"library")))throw new IOException();
        foreach(var child in Metadata.Concat(new[]{"library","media","tags","queue.json"})){
            var item=Path.Combine(dir,child);
            if(File.Exists(item)||Directory.Exists(item))Plain(item);
        }
    }
    internal Library Open(string assets){
        if(!Custom)return new Library(assets,Default);
        var path=JsonSerializer.Deserialize<string>(File.ReadAllText(Pointer))??throw new IOException();
        Check(path);
        return Available(assets,path);
    }
    static Library Available(string assets,string path){
        var lib=new Library(assets,path);
        if(lib.FolderUnavailable)throw new IOException();
        return lib;
    }
    internal Library Restore(string assets){
        var lib=Available(assets,Default);
        File.Delete(Pointer);
        return lib;
    }
    internal string Destination(string parent,string current){
        string folder=Path.TrimEndingDirectorySeparator(Desktop.ExplorerPath(parent));
        var target=Same(Path.GetFileName(folder),Name)?folder:Path.Combine(folder,Name);
        foreach(string dir in new[]{Default,current}){
            string old=Path.TrimEndingDirectorySeparator(Desktop.ExplorerPath(dir))+"\\";
            if((target+"\\").StartsWith(old,StringComparison.OrdinalIgnoreCase)||
               old.StartsWith(target+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException();
        }
        if(File.Exists(target))throw new IOException();
        if(Directory.Exists(target))Check(target);
        return target;
    }
    internal Library Change(Library source,string target,bool copy){
        if(Same(target,Default))return Restore(source.Assets);
        if(!Same(Destination(Path.GetDirectoryName(target)!,source.Home),target))throw new IOException();
        if(copy)Copy(source,target);
        Check(target);
        var next=Available(source.Assets,target);
        TagStore.WriteJson(Pointer,target);
        return next;
    }
    static void Copy(Library source,string target){
        var stage=Path.Combine(Path.GetDirectoryName(target)!,".stickers-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try{
            foreach(string file in Metadata){
                var path=Path.Combine(source.Home,file);
                if(File.Exists(path)){Plain(path);File.Copy(path,Path.Combine(stage,file));}
            }
            // Only managed files. Exclude pending recognition jobs, logs and unrelated files.
            void CopyFiles(string name,string pattern){
                var from=Path.Combine(source.Home,name);
                if(name!="library"&&!Directory.Exists(from))return;
                Plain(from);
                var to=Directory.CreateDirectory(Path.Combine(stage,name));
                foreach(string file in Directory.EnumerateFiles(from)){
                    var leaf=Path.GetFileName(file);
                    if(!Regex.IsMatch(leaf,pattern,RegexOptions.IgnoreCase))continue;
                    Plain(file);
                    var path=Path.Combine(to.FullName,leaf);
                    File.Copy(file,path);
                    if(new FileInfo(file).Length!=new FileInfo(path).Length)throw new IOException();
                }
            }
            CopyFiles("library",@"^.+--[a-f0-9]{16}\.(png|jpe?g|gif|webp)$");
            CopyFiles("tags",@"^u-[a-f0-9]{16}\.json$");
            CopyFiles("media",@"^u-[a-f0-9]{16}(\.anim)?\.png$");
            File.WriteAllText(Path.Combine(stage,Marker),"1");
            Directory.Move(stage,target);
        }finally{
            if(Directory.Exists(stage))Directory.Delete(stage,true);
        }
    }
}
