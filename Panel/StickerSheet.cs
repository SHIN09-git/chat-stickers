using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SkiaSharp;

namespace ChatStickers;

// Pack only the already sanitized PNGs. Numbers live above the pictures, never over text.
internal static class StickerSheet {
    const int Header=14, Gap=2;
    const int MaxWidth=1440, MaxHeight=1344;
    internal readonly record struct Tile(int Source,int Width,int Height,bool Animated) {
        public int Pitch=>Math.Max(24,Width)+Gap;
        public int Rise=>Height+Header+Gap;
    }
    internal readonly record struct Placement(Tile Tile,int Number,int Page,int X,int Y);
    internal sealed record Sheet(List<string> Files,Placement[] Cells){
        internal T[] InDisplayOrder<T>(IReadOnlyList<T> originals)=>
            Cells.Select(c=>originals[c.Tile.Source-1]).ToArray();
        internal int[] MovingNumbers()=>Cells.Where(c=>c.Tile.Animated).Select(c=>c.Number).ToArray();
    }
    sealed class Row(int height) {
        public int Height=>height;
        public int Width;
        public readonly List<Tile> Tiles=new();
    }

    static Tile Measure(string path,int source,bool animated,bool compact){
        using var image=SKBitmap.Decode(path)??throw new InvalidDataException();
        int w=image.Width,h=image.Height,side=Math.Max(w,h);
        int limit=compact?PreviewDetail.Limit(image,animated):side;
        double scale=Math.Min(1,limit/(double)side);
        return new(source,Math.Max(1,(int)Math.Round(w*scale)),Math.Max(1,(int)Math.Round(h*scale)),animated);
    }

    // Pack similar heights together. Smaller tiles can fill the end of any earlier row.
    static List<Row> MakeRows(Tile[] tiles,int limit){
        var rows=new List<Row>();
        foreach(var t in tiles){
            Row? fit=null;
            foreach(var r in rows){
                if(r.Width+t.Pitch<=limit && (fit==null||r.Width>fit.Width))fit=r;
            }
            if(fit==null){fit=new Row(t.Rise);rows.Add(fit);}
            fit.Tiles.Add(t);
            fit.Width+=t.Pitch;
        }
        return rows;
    }

    internal static Placement[] Layout(Tile[] tiles){
        if(tiles.Length==0)return Array.Empty<Placement>();
        var sorted=tiles.OrderByDescending(t=>t.Rise).ThenByDescending(t=>t.Pitch).ToArray();
        var best=new List<Row>();
        long lowest=long.MaxValue;
        // Compare actual bounding boxes, including page breaks and the cost of extra attachments.
        int widest=sorted.Max(t=>t.Pitch);
        if(widest>MaxWidth||sorted[0].Rise>MaxHeight)throw new InvalidDataException();
        for(int limit=MaxWidth;limit>=widest;limit-=8){
            var rows=MakeRows(sorted,limit);
            int width=0,height=0;
            long cost=0;
            foreach(var row in rows){
                if(height+row.Height>MaxHeight){
                    cost+=PageCost(width,height);
                    height=width=0;
                }
                height+=row.Height;
                width=Math.Max(width,row.Width);
            }
            cost+=PageCost(width,height);
            if(cost<lowest){best=rows;lowest=cost;}
        }
        var cells=new List<Placement>(tiles.Length);
        int bottom=0,page=1;
        foreach(var row in best){
            if(bottom+row.Height>MaxHeight){page++;bottom=0;}
            int x=0;
            foreach(var tile in row.Tiles){
                cells.Add(new(tile,cells.Count+1,page,x,bottom));
                x+=tile.Pitch;
            }
            bottom+=row.Height;
        }
        return cells.ToArray();
        static long PageCost(int w,int h)=>(long)w*h+32L*Math.Abs(w-h)+65536;
    }

    internal static Sheet Pack(string work,int count,List<int> moving){
        var tiles=Enumerable.Range(1,count).Select(n=>Measure(Path.Combine(work,n+".png"),n,moving.Contains(n),count>10)).ToArray();
        var cells=Layout(tiles);
        var files=new List<string>();
        foreach(var group in cells.GroupBy(p=>p.Page)){
            int w=group.Max(p=>p.X+p.Tile.Pitch);
            int h=group.Max(p=>p.Y+p.Tile.Rise);
            string path=Path.Combine(work,$"sheet-{group.Key}.png");
            Draw(work,group,w,h,path);
            files.Add(path);
        }
        return new(files,cells);
    }
    static void Draw(string work,IEnumerable<Placement> cells,int width,int height,string file){
        using var bitmap=new SKBitmap(width,height,SKColorType.Bgra8888,SKAlphaType.Opaque);
        using var canvas=new SKCanvas(bitmap);
        canvas.Clear(new SKColor(205,209,214));
        using var face=SKTypeface.FromFamilyName("Arial",SKFontStyle.Bold);
        using var font=new SKFont(face,13);
        using var ink=new SKPaint{Color=SKColors.White,IsAntialias=true};
        using var header=new SKPaint{Color=new SKColor(36,45,58)};
        using var paper=new SKPaint{Color=new SKColor(243,244,246)};
        foreach(var p in cells){
            var t=p.Tile;
            using var input=SKBitmap.Decode(Path.Combine(work,t.Source+".png"))??throw new InvalidDataException();
            var rect=SKRect.Create(p.X,p.Y+Header,t.Width,t.Height);
            canvas.DrawRect(rect,paper);
            canvas.DrawRect(SKRect.Create(p.X,p.Y,Math.Max(24,t.Width),Header),header);
            canvas.DrawText(p.Number.ToString(System.Globalization.CultureInfo.InvariantCulture),p.X+3,p.Y+12,SKTextAlign.Left,font,ink);
            using var img=SKImage.FromBitmap(input);
            canvas.DrawImage(img,rect,new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        canvas.Flush();
        using var data=bitmap.Encode(SKEncodedImageFormat.Png,100);
        using var stream=File.Create(file);
        data.SaveTo(stream);
    }
}
