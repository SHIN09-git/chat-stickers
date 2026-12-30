using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ChatStickers;

// The original files never enter an encoder. Only panel and model previews are resized.
internal sealed class Motion:IDisposable {
    readonly SKCodec codec;
    readonly SKImageInfo full;
    readonly SKBitmap surface;
    readonly SKCodecFrameInfo[] frames;
    readonly int count;
    int previous=-1;
    public bool Animated=>count>1;
    public int Count=>count;
    public static bool Supported(string filename)=>Path.GetExtension(filename).ToLowerInvariant() is ".gif" or ".webp";
    static SKCodec? Open(string path){
        var length=new FileInfo(path).Length;
        if(length<=0||length>20*1024*1024)throw new InvalidDataException();
        return SKCodec.Create(path);
    }
    public Motion(string path):this(Open(path),Path.GetExtension(path).ToLowerInvariant()){}
    internal Motion(byte[] data,string extension):this(SKCodec.Create(new MemoryStream(data,false)),extension){}
    Motion(SKCodec? source,string type){
        codec=source??throw new InvalidDataException("图片格式不正确");
        try{
            if(!((type==".gif"&&codec.EncodedFormat==SKEncodedImageFormat.Gif)||(type==".webp"&&codec.EncodedFormat==SKEncodedImageFormat.Webp)))
                throw new InvalidDataException("扩展名与图片格式不符");
            var sz=codec.Info;
            if(sz.Width<1||sz.Height<1||(long)sz.Width*sz.Height>20000000||Math.Max(sz.Width,sz.Height)>12000)throw new InvalidDataException("图片尺寸过大");
            count=Math.Max(1,codec.FrameCount);
            frames=count>1?codec.FrameInfo:Array.Empty<SKCodecFrameInfo>();
            if(count>1 && frames.Length!=count)throw new InvalidDataException("无法读取动画帧");
            full=new SKImageInfo(sz.Width,sz.Height,SKColorType.Bgra8888,SKAlphaType.Premul);
            surface=new SKBitmap(full);
        }catch{codec.Dispose();throw;}
    }
    public void Dispose(){surface.Dispose();codec.Dispose();}
    int Delay(int i){
        var ms=frames[i].Duration;
        return ms<=10?100:Math.Min(ms,60000);
    }
    public BitmapSource Frame(int n,int maxSide){
        // Reuse the previous canvas only for the exact dependency named by the decoder.
        var prior=n>0 && previous>=0 && frames[n].RequiredFrame==previous?previous:-1;
        var options=new SKCodecOptions(n,prior);
        if(codec.GetPixels(full,surface.GetPixels(),surface.RowBytes,options)!=SKCodecResult.Success)
            throw new InvalidDataException("无法解码表情图片");
        surface.NotifyPixelsChanged();
        previous=n;
        var ratio=maxSide>0?Math.Min(1.0,maxSide/(double)Math.Max(full.Width,full.Height)):1;
        int width=Math.Max(1,(int)Math.Round(full.Width*ratio)),height=Math.Max(1,(int)Math.Round(full.Height*ratio));
        using var scaled=ratio<1?surface.Resize(new SKSizeI(width,height),new SKSamplingOptions(SKFilterMode.Linear)):null;
        var source=scaled??surface;
        if(source.Width!=width || source.Height!=height) throw new InvalidDataException("无法生成缩略图");
        var image=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,source.GetPixels(),source.ByteCount,source.RowBytes);
        image.Freeze();return image;
    }
    public static void SavePng(BitmapSource source,string path){
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream=File.Create(path);encoder.Save(stream);
    }
    public static string Poster(string home,string id,bool animated)=>Path.Combine(home,"media",id+(animated?".anim.png":".png"));
    public static void Index(string home,string path,string id){
        using var coder=new Motion(path);
        Index(home,coder,id);
    }
    public static void Index(string home,Motion coder,string id){
        Index(home,coder.Frame(0,156),id,coder.Animated);
    }
    internal static void Index(string home,BitmapSource cover,string id,bool animated){
        Directory.CreateDirectory(Path.Combine(home,"media"));
        var output=Poster(home,id,animated);
        SavePng(cover,output+".tmp");File.Move(output+".tmp",output,true);
    }
    int[] Sample(int max){
        int n=Math.Min(count,max);
        if(n==1)return new[]{0};
        return Enumerable.Range(0,n).Select(i=>(int)Math.Round(i*(count-1.0)/(n-1))).ToArray();
    }
    internal const int PreviewTile=156, PreviewGap=4;
    internal const byte Spacer=218;
    // Use the same geometry for motion analysis and rendering; unused cells stay gray.
    public BitmapSource ContactSheet(){
        if(!Animated)return Frame(0,320);
        var indices=Sample(6);
        const int tile=PreviewTile, gap=PreviewGap;
        int cols=indices.Length<=4?2:3,rows=(indices.Length+cols-1)/cols;
        int w=cols*tile+(cols-1)*gap,h=rows*tile+(rows-1)*gap;
        var bytes=new byte[w*h*4];
        for(int j=0;j<bytes.Length;j+=4){
            bytes[j]=bytes[j+1]=bytes[j+2]=Spacer;bytes[j+3]=255;
        }
        for(int i=0;i<indices.Length;i++){
            var frame=Frame(indices[i],tile);
            int left=(i%cols)*(tile+gap),top=(i/cols)*(tile+gap);
            for(int y=top;y<top+tile;y++) Array.Fill(bytes,(byte)255,4*(y*w+left),tile*4);
            int x0=left+(tile-frame.PixelWidth)/2, y0=top+(tile-frame.PixelHeight)/2;
            var stride=frame.PixelWidth*4;
            var data=new byte[stride*frame.PixelHeight];
            frame.CopyPixels(data,stride,0);
            for(int j=0;j<data.Length;j+=4){
                int k=((y0+j/stride)*w+x0+(j%stride)/4)*4;
                int a=data[j+3];
                for(int c=0;c<3;c++)bytes[k+c]=(byte)Math.Min(255,data[j+c]+255-a);
            }
        }
        var sheet=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bytes,w*4);
        sheet.Freeze();return sheet;
    }
    public record Step(BitmapSource Picture,int Milliseconds);
    // Show the first frame as soon as it is ready. Keep a short decode lead, then replay
    // the in-memory loop without reopening the original or decoding it on every pass.
    internal static async Task Play(Func<Motion> open,Action<BitmapSource> show,CancellationToken token){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        var lead=System.Threading.Channels.Channel.CreateBounded<Step>(2);
        var worker=Task.Run(async ()=>{
            try{
                using var motion=open();
                foreach(var frame in motion.Decode(stop.Token))
                    await lead.Writer.WriteAsync(frame,stop.Token).ConfigureAwait(false);
                lead.Writer.TryComplete();
            }catch(Exception ex){lead.Writer.TryComplete(ex);}
        });
        var frames=new List<Step>();
        try{
            await foreach(var frame in lead.Reader.ReadAllAsync(token)){
                token.ThrowIfCancellationRequested();
                frames.Add(frame);show(frame.Picture);
                await Task.Delay(frame.Milliseconds,token);
            }
            while(frames.Count>0&&!token.IsCancellationRequested){
                foreach(var frame in frames){
                    token.ThrowIfCancellationRequested();
                    show(frame.Picture);
                    await Task.Delay(frame.Milliseconds,token);
                }
            }
        }finally{stop.Cancel();await worker;}
    }
#if DEBUG
    public static List<Step> Preview(string path,CancellationToken token){
        using var source=new Motion(path);
        return source.Decode(token).ToList();
    }
#endif
    IEnumerable<Step> Decode(CancellationToken token){
        var indexes=Sample(150);
        var side=Math.Min(144,(int)Math.Sqrt(4*1024*1024.0/(4*indexes.Length)));
        for(int i=0;i<indexes.Length;i++){
            token.ThrowIfCancellationRequested();
            int n=indexes[i],end=i+1<indexes.Length?indexes[i+1]:Count;
            var picture=Frame(n,side);
            int delay=Animated?Enumerable.Range(n,end-n).Sum(Delay):120;
            yield return new Step(picture,delay);
        }
    }
}
