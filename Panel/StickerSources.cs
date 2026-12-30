using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace ChatStickers;

internal enum ImportFrom { QQ, Clipboard, Folder }
internal record StickerFolder(string Label,string Folder,string Title,int Depth=1,bool NewestFirst=false,StickerAccount? Account=null) {
    public IEnumerable<StickerInput> Images(CancellationToken token) {
        if(!StickerSources.SafeDirectory(Folder))yield break;
        var settings=new EnumerationOptions{IgnoreInaccessible=true,RecurseSubdirectories=Depth>0,MaxRecursionDepth=Depth,
            AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Offline};
        int n=0;
        IEnumerable<FileInfo> files=new DirectoryInfo(Folder).EnumerateFiles("*",settings);
        if(NewestFirst){
            // QQ may populate multiple cache entries with the same creation time during sync.
            files=files.OrderByDescending(f=>{token.ThrowIfCancellationRequested();return f.CreationTimeUtc;})
                       .ThenByDescending(f=>f.LastWriteTimeUtc).ThenBy(f=>f.FullName,StringComparer.OrdinalIgnoreCase);
        }
        foreach(var file in files){
            token.ThrowIfCancellationRequested();
            var path=file.FullName;
            if(!StickerSources.LocalFile(path))continue;
            var ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext is not ("" or ".jpg" or ".jpeg" or ".gif" or ".png" or ".webp" or ".dat" or ".thumb"))continue;
            yield return Title.Length==0?StickerInput.File(path):new StickerInput(Title+" "+(++n),path);
        }
    }
}

internal static class StickerSources {
    static readonly string[] QQPaths={@"nt_qq\nt_data\Emoji\personal_emoji\Ori",@"nt_qq\nt_data\Emoji\personal-emoji\Ori"};
    // Do not probe network shares or follow links from a cache or a path setting.
    internal static bool LocalFile(string path){
        try{
            if(path.Length<3 || !char.IsAsciiLetter(path[0]) || path[1]!=':' || !Path.IsPathFullyQualified(path))return false;
            var drive=new DriveInfo(path[..3]);
            return drive.DriveType is DriveType.Fixed or DriveType.Removable;
        }catch{return false;}
    }
    internal static bool SafeDirectory(string path){
        if(!LocalFile(path))return false;
        try{
            for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
                if(!dir.Exists || (dir.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            return true;
        }catch{return false;}
    }
    static string ReadSetting(string file,string key){
        try{
            if(!File.Exists(file)||new FileInfo(file).Length>16384)return "";
            var bytes=File.ReadAllBytes(file);
            string text;
            try{text=new UTF8Encoding(false,true).GetString(bytes);}
            catch(DecoderFallbackException){
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                text=Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage).GetString(bytes);
            }
            foreach(var raw in text.TrimStart('\uFEFF').Split('\n')){
                var line=raw.Trim();
                var parts=line.Split('=',2);
                if(parts.Length==2 && parts[0].Trim().Equals(key,StringComparison.OrdinalIgnoreCase))
                    return parts[1].Trim().Trim('"');
            }
        }catch{}
        return "";
    }
    internal static List<StickerFolder> DiscoverQQ(string? extra=null){
        var shared=Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments);
        var paths=new List<string>{
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ReadSetting(Path.Combine(shared,@"Tencent\QQ\UserDataInfo.ini"),"UserDataSavePath")
        };
        if(extra!=null)paths.Insert(0,extra);
        return FindQQAccounts(paths);
    }

    internal static List<StickerFolder> FindQQAccounts(IEnumerable<string> paths){
        const string name="Tencent Files";
        var result=new List<StickerFolder>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var value in paths.Where(SafeDirectory)){
            var parent=Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
            // A user may pick the data root, an account, or the sticker subfolder.
            var root=Path.Combine(parent,name);
            for(var dir=new DirectoryInfo(parent);dir!=null;dir=dir.Parent)
                if(dir.Name.Equals(name,StringComparison.OrdinalIgnoreCase)){root=dir.FullName;break;}
            if(!seen.Add(root)||!SafeDirectory(root))continue;
            try{
                foreach(var account in Directory.EnumerateDirectories(root)){
                    if(!SafeDirectory(account))continue;
                    var id=Path.GetFileName(account);
                    if(!id.All(char.IsAsciiDigit))continue;
                    var profile=new StickerAccount(account);
                    if(!profile.Active())continue;
                    var suffix=id.Length>4?id[^4..]:"····";
                    var folder=QQPaths.Select(r=>Path.Combine(account,r)).FirstOrDefault(SafeDirectory)
                        ??Path.Combine(account,QQPaths[0]);
                    result.Add(new StickerFolder("QQ  ·  **"+suffix,folder,"QQ 表情",NewestFirst:true,Account:profile));
                }
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
        return result.OrderByDescending(x=>Directory.GetLastWriteTimeUtc(x.Folder)).ToList();
    }

    internal static StickerFolder Manual(string path){
        if(!SafeDirectory(path))throw new IOException("请选择本机表情文件夹");
        foreach(var relative in QQPaths.Append("Ori")){
            var exact=Path.Combine(path,relative);
            if(SafeDirectory(exact))return new("所选表情目录",exact,"");
        }
        return new("所选文件夹",path,"",0);
    }
}
