using System;
using SkiaSharp;

namespace ChatStickers;

// Analyze only the bounded, metadata-free preview.
internal static class PreviewDetail {
    // Count contrast changes over two pixels. Multiple dense scanlines suggest fine print.
    static int StrongestRow(byte[] gray,int stride,int offset,int width,int height){
        int first=0,second=0,third=0;
        for(int row=0;row<height;row++){
            int start=offset+row*stride,n=0;
            for(int p=start+2;p<start+width;p++)
                if(Math.Abs(gray[p]-gray[p-2])>=55)n++;
            if(n>=first){third=second;second=first;first=n;}
            else if(n>=second){third=second;second=n;}
            else if(n>third)third=n;
        }
        return third;
    }

    static int MotionLimit(byte[] gray,int width,int height){
        const int unit=Motion.PreviewTile, step=unit+Motion.PreviewGap;
        int cols=(width+Motion.PreviewGap)/step;
        if(cols is not (2 or 3)||width!=cols*step-Motion.PreviewGap||height!=2*step-Motion.PreviewGap)
            return Math.Max(width,height);
        int previous=-1,changes=0,pairs=0;
        for(int row=0;row<2;row++){
            for(int col=0;col<cols;col++){
                int start=row*step*width+col*step;
                // Ignore the flat gray filler at the end of a partially filled animation.
                if(gray[start]==Motion.Spacer && IsBlank(start))continue;
                if(StrongestRow(gray,width,start,unit,unit)*3>=unit)return cols*124;
                if(previous>=0){
                    for(int y=0;y<unit;y++)
                        for(int x=y*width;x<y*width+unit;x++)
                            if(Math.Abs(gray[start+x]-gray[previous+x])>24)changes++;
                    pairs++;
                }
                previous=start;
            }
        }
        // Preserve subtle changes (a glance, fingers moving) rather than shrinking all GIFs equally.
        return cols*(pairs==0 || changes<0.09*pairs*unit*unit ? 112 : 84);

        bool IsBlank(int start){
            for(int y=0;y<unit;y++)
                for(int x=start+y*width;x<start+y*width+unit;x++)
                    if(gray[x]!=Motion.Spacer)return false;
            return true;
        }
    }

    internal static int Limit(SKBitmap image,bool animated){
        int w=image.Width,h=image.Height,side=Math.Max(w,h);
        if(side<=108||Math.Min(w,h)*2<side||image.BytesPerPixel!=4)return side;
        var gray=new byte[w*h];
        var pixels=image.GetPixelSpan();
        // Prepared PNGs decode as 32-bit premultiplied BGRA/RGBA. Treat transparency as paper.
        for(int y=0;y<h;y++){
            int k=y*image.RowBytes;
            for(int x=0;x<w;x++,k+=4){
                int l=(pixels[k]+2*pixels[k+1]+pixels[k+2])/4;
                gray[y*w+x]=(byte)Math.Min(255,l+255-pixels[k+3]);
            }
        }
        if(animated)return MotionLimit(gray,w,h);
        int strokes=StrongestRow(gray,w,0,w,h);
        if(strokes*3>=w)return side;
        if(side<=256)return 108;
        return strokes*14>=w?208:144;
    }
}
