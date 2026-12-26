using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Wallpaper {
internal sealed class Frame {
    internal int W=2420,H=1668,Fit=0;
    internal bool Jpeg;
    internal double X=0.5,Y=0.5,Zoom=1;
    internal const double Safe=1668.0/2420.0;
    internal Frame Copy(){return (Frame)MemberwiseClone();}
    internal bool Valid { get{return W>0 && H>0 && W<=16384 && H<=16384 && (long)W*H<=64000000L;} }
    internal Rect Bounds(BitmapSource src) {
        double x=W/(double)src.PixelWidth,y=H/(double)src.PixelHeight;
        double s=Fit==0?Math.Max(x,y)*Zoom:Math.Min(x,y);
        double w=src.PixelWidth*s,h=src.PixelHeight*s;
        return new Rect((W-w)*(Fit==0?X:0.5),(H-h)*(Fit==0?Y:0.5),w,h);
    }
    internal Brush Back {
        get{return Fit==2?Brushes.Black:(Fit==1 || Jpeg?Brushes.White:Brushes.Transparent);}
    }
    internal BitmapSource Make(BitmapSource src) {
        if(!Valid)throw new InvalidDataException("请输入有效的输出尺寸。");
        Rect r=Bounds(src);
        if(Fit==0 && !Jpeg && Math.Abs(r.Width-src.PixelWidth)<0.000001 && Math.Abs(r.Height-src.PixelHeight)<0.000001) {
            if(W==src.PixelWidth && H==src.PixelHeight)return src;
            var original=new CroppedBitmap(src,new Int32Rect((int)Math.Round(-r.X),(int)Math.Round(-r.Y),W,H));
            original.Freeze();return original;
        }
        // Only draw the visible portion, even at very large zoom levels.
        Rect hit=Rect.Intersect(r,new Rect(0,0,W,H));
        double scale=src.PixelWidth/r.Width;
        Rect sample=new Rect((hit.Left-r.Left)*scale,(hit.Top-r.Top)*scale,hit.Width*scale,hit.Height*scale);
        var brush=new ImageBrush(src){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=sample,Stretch=Stretch.Fill};
        var vis=new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(vis,BitmapScalingMode.HighQuality);
        RenderOptions.SetEdgeMode(vis,EdgeMode.Aliased);
        using(var dc=vis.RenderOpen()){
            dc.DrawRectangle(Back,null,new Rect(0,0,W,H));
            dc.DrawRectangle(brush,null,hit);
        }
        var dst=new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        dst.Render(vis);dst.Freeze();return dst;
    }
    internal void Save(BitmapSource src,string path,bool replace) {
        BitmapSource b=Make(src);
        BitmapEncoder enc=Jpeg?(BitmapEncoder)new JpegBitmapEncoder{QualityLevel=96}:new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        string tmp=Path.Combine(Path.GetDirectoryName(path),".wallpaper-"+Guid.NewGuid().ToString("N")+".tmp");
        bool made=false;
        try {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                made=true;enc.Save(stream);
            }
            if(replace && File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
            made=false;
        } finally {if(made && File.Exists(tmp))File.Delete(tmp);}
    }
}
}
