using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace ChatStickers;

// A preview keeps only a thumbnail and content ID. Files must still match when confirmed.
internal record StickerInput(string Title,string? FileName=null,byte[]? Bytes=null,string? Expected=null) {
    const int MaxSize=20*1024*1024;
    // Only trusted after Read has rechecked the selected original against Expected.
    internal BitmapSource? ValidatedPreview {get;init;}
    internal bool WasAnimated {get;init;}
    public static StickerInput File(string path)=>new(Path.GetFileNameWithoutExtension(path),path);
    static string Extension(ReadOnlySpan<byte> header){
        if(header.StartsWith("GIF87a"u8)||header.StartsWith("GIF89a"u8))return ".gif";
        if(header[0]==0x89 && header[1..].StartsWith("PNG\r\n\u001a\n"u8))return ".png";
        if(header[0]==0xff && header[1]==0xd8 && header[2]==0xff)return ".jpg";
        if(header.StartsWith("RIFF"u8)&&header[8..].StartsWith("WEBP"u8))return ".webp";
        throw new InvalidDataException();
    }
    public StickerData Read(){
        byte[] bytes;
        if(FileName!=null){
            using var fs=OpenImage(FileName);
            bytes=new byte[fs.Length];fs.ReadExactly(bytes);
        }else if(Bytes is {Length:>=12 and <=MaxSize})bytes=Bytes;
        else throw new InvalidDataException();
        var ext=Extension(bytes);
        string id="u-"+Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant();
        if(Expected!=null && Expected!=id)throw new IOException("原图已变化");
        return new(bytes,ext,id);
    }
    // Prefer an original image to a bitmap rendering. A messaging app may advertise
    // a private cache path and still offer a normal image through a second format.
    static bool PictureFile(StickerInput file){
        try{
            using var stream=OpenImage(file.FileName!);
            return true;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or InvalidDataException){return false;}
    }
    static FileStream OpenImage(string path){
        var f=new FileInfo(path);
        if(!f.Exists || (f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)throw new IOException();
        var fs=f.OpenRead();
        try{
            if(fs.Length is <12 or >MaxSize)throw new InvalidDataException();
            Span<byte> header=stackalloc byte[12];
            fs.ReadExactly(header);
            Extension(header);
            fs.Position=0;
            return fs;
        }catch{fs.Dispose();throw;}
    }
    static byte[]? ReadPayload(object? raw){
        if(raw is byte[] bytes)return bytes.Length is >=12 and <=MaxSize?bytes:null;
        if(raw is not Stream stream||!stream.CanRead)return null;
        if(stream.CanSeek){
            if(stream.Length is <12 or >MaxSize)return null;
            stream.Position=0;
            var buf=new byte[stream.Length];stream.ReadExactly(buf);return buf;
        }
        using var result=new MemoryStream();
        var block=new byte[32768];
        int n;
        while((n=stream.Read(block))>0){
            if(result.Length+n>MaxSize)return null;
            result.Write(block,0,n);
        }
        return result.Length<12?null:result.ToArray();
    }
    static object? Format(IDataObject data,string name,bool convert=false){
        try{return data.GetDataPresent(name,convert)?data.GetData(name,convert):null;}
        catch(Exception e)when(e is not OutOfMemoryException){return null;}
    }
    // Read only file/image formats explicitly offered during a paste or drop.
    // Private app data, chat text, HTML and URLs are not sources of pictures.
    internal static List<StickerInput> Transfer(IDataObject data,out bool bitmapOnly,StickerAccount? account=null){
        bitmapOnly=false;
        var paths=Format(data,DataFormats.FileDrop,true) as string[]??Array.Empty<string>();
        var files=paths.Where(StickerSources.LocalFile).Where(System.IO.File.Exists).Select(File).ToList();
        if(files.Count>1)return files;
        if(files.Count==1){
            var file=files[0];
            // A path in another profile must not fall back to the same picture's bytes.
            if(!new ImportAccess(account).Allows(file))return files;
            if(PictureFile(file))return files;
        }
        foreach(var kind in new[]{"image/gif","GIF","image/webp","WebP","FileContents","PNG","image/png","JFIF","image/jpeg"}){
            try{
                var bytes=ReadPayload(Format(data,kind));
                if(bytes==null)continue;
                Extension(bytes);
                return new(){new("粘贴的表情",Bytes:bytes)};
            }catch(Exception ex)when(ex is not OutOfMemoryException){continue;}
        }
        if(Format(data,DataFormats.Bitmap,true) is BitmapSource image
           && image.PixelWidth<=12000 && image.PixelHeight<=12000 && (long)image.PixelWidth*image.PixelHeight<=20000000){
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var buffer=new MemoryStream();
            encoder.Save(buffer);
            if(buffer.Length>MaxSize)throw new InvalidDataException();
            bitmapOnly=true;
            return new(){new("粘贴的表情",Bytes:buffer.ToArray())};
        }
        return new();
    }
}

internal record StickerData(byte[] Bytes,string Extension,string Id){
    public bool Media=>Extension is ".gif" or ".webp";
    public BitmapSource Thumbnail(out bool animated){
        animated=false;
        if(Media){
            using var video=new Motion(Bytes,Extension);
            animated=video.Animated;
            return video.Frame(0,156);
        }
        using var stream=new MemoryStream(Bytes,false);
        return Library.Read(stream,156);
    }
}

internal record ImportTile(StickerInput Input,BitmapSource Thumbnail,bool Animated);
internal class ImportBatch {
    // Session-only, bounded cache. Never retain clipboard data or original file bytes.
    readonly record struct Stamp(string File,long Length,long Created,long Modified);
    sealed record Cached(string Id,BitmapSource Picture,bool Animated);
    static readonly Dictionary<Stamp,LinkedListNode<(Stamp Key,Cached Value)>> previews=new();
    static readonly LinkedList<(Stamp Key,Cached Value)> recency=new();
    static Stamp? ReadStamp(StickerInput input){
        if(input.FileName==null||input.Expected!=null)return null;
        var file=new FileInfo(input.FileName);
        if(!file.Exists||(file.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return null;
        return new(file.FullName,file.Length,file.CreationTimeUtc.Ticks,file.LastWriteTimeUtc.Ticks);
    }
    static Cached? Find(Stamp? stamp){
        lock(previews){
            if(stamp is not Stamp key||!previews.TryGetValue(key,out var node))return null;
            recency.Remove(node);recency.AddFirst(node);
            return node.Value.Value;
        }
    }
    static void Put(Stamp stamp,Cached data){
        lock(previews){
            if(previews.ContainsKey(stamp))return;
            previews.Add(stamp,recency.AddFirst((stamp,data)));
            if(previews.Count>128){
                previews.Remove(recency.Last!.Value.Key);recency.RemoveLast();
            }
        }
    }
    public List<ImportTile> Tiles {get;}=new();
    public int Duplicates,Skipped,Denied;
    public static ImportBatch Scan(IEnumerable<StickerInput> inputs,IEnumerable<string> known,CancellationToken token,StickerAccount? account=null){
        var access=new ImportAccess(account);
        var ids=known.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result=new ImportBatch();
        foreach(var input in inputs){
            token.ThrowIfCancellationRequested();
            try{
                if(!access.Allows(input)){result.Denied++;continue;}
                var stamp=ReadStamp(input);
                var preview=Find(stamp);
                if(preview==null){
                    var data=input.Read();
                    if(ids.Contains(data.Id)){result.Duplicates++;continue;}
                    var image=data.Thumbnail(out var animated);
                    preview=new Cached(data.Id,image,animated);
                    if(stamp is Stamp key && ReadStamp(input)==key)Put(key,preview);
                }
                if(!ids.Add(preview.Id)){result.Duplicates++;continue;}
                var verified=input with{Expected=preview.Id,ValidatedPreview=preview.Picture,WasAnimated=preview.Animated};
                result.Tiles.Add(new(verified,preview.Picture,preview.Animated));
            }catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException)){result.Skipped++;}
        }
        return result;
    }
}
