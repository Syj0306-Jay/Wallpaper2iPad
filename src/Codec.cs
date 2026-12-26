using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;

namespace Wallpaper {
internal static class Codec {
    public const int MaxBytes = 384 * 1024 * 1024;
    public static void CheckSize(int w,int h) {
        if(w<1 || h<1 || w>32768 || h>32768 || (long)w*h>72000000)
            throw new InvalidDataException("图像尺寸异常或超过 7200 万像素。");
    }
    static int Extra(byte[] block, ref int src, int n) {
        if(n<15) return n;
        int k;
        do {
            if(src==block.Length || n>MaxBytes) throw new InvalidDataException("压缩数据不完整。");
            k=block[src++]; n+=k;
        } while(k==255);
        return n;
    }
    internal static byte[] Unpack(byte[] block, int size) {
        if(size<1 || size>MaxBytes) throw new InvalidDataException("纹理解压尺寸异常。");
        byte[] dst=new byte[size];
        int s=0,d=0;
        while(s<block.Length) {
            int tag=block[s++];
            int n=Extra(block,ref s,tag>>4);
            if(block.Length-s<n || size-d<n) throw new InvalidDataException("纹理数据损坏。");
            Buffer.BlockCopy(block,s,dst,d,n); s+=n; d+=n;
            if(s==block.Length) break;
            if(block.Length-s<2) throw new InvalidDataException("纹理压缩块不完整。");
            int dist=block[s]+256*block[s+1]; s+=2;
            n=4+Extra(block,ref s,tag&15);
            if(dist<1 || dist>d || size-d<n) throw new InvalidDataException("无效的纹理压缩块。");
            if(n<=dist){Buffer.BlockCopy(dst,d-dist,dst,d,n);d+=n;}
            else for(int j=0;j<n;j++){dst[d]=dst[d-dist];d++;}
        }
        if(d!=size) throw new InvalidDataException("纹理解压长度不匹配。");
        return dst;
    }
    static int Mix(int a,int b,int m,int n) {
        int c=0;
        for(int i=0;i<24;i+=8)c|=((((a>>i)&255)*m+((b>>i)&255)*n)/(m+n))<<i;
        return c;
    }
    static int Color565(int c) {
        int r=c>>11,g=(c>>5)&63,b=c&31;
        return (((r<<3)|(r>>2))<<16)|(((g<<2)|(g>>4))<<8)|((b<<3)|(b>>2));
    }
    internal static int[] Pixels(byte[] p,int w,int h,int fmt) {
        CheckSize(w,h);
        int[] dest=new int[w*h];
        if(fmt==0 || fmt==8 || fmt==9) {
            int step=fmt==0?4:(fmt==8?2:1);
            if(p.Length<w*h*step) throw new InvalidDataException("像素数据不完整。");
            for(int i=0,j=0;i<dest.Length;i++,j+=step) {
                if(step==4)dest[i]=p[j+3]<<24|p[j]<<16|p[j+1]<<8|p[j+2];
                else if(step==2)dest[i]=(255<<24)|p[j]<<16|p[j+1]<<8;
                else dest[i]=(255<<24)|p[j]*0x10101;
            }
            return dest;
        }
        if(fmt!=7 && fmt!=6 && fmt!=4)throw new NotSupportedException("不支持这种纹理编码（"+fmt+"）。");
        int bx=(w+3)/4,by=(h+3)/4, stride=fmt==7?8:16;
        if(p.Length<bx*by*stride) throw new InvalidDataException("DXT 纹理数据不完整。");
        Parallel.For(0,by,y=>{
            int[] rgb=new int[4],alpha=new int[8];
            for(int x=0;x<bx;x++) {
                int start=(y*bx+x)*stride,o=start+stride-8;
                int a=BitConverter.ToUInt16(p,o),b=BitConverter.ToUInt16(p,o+2);
                rgb[0]=Color565(a); rgb[1]=Color565(b);
                bool transparent=fmt==7 && a<=b;
                rgb[2]=Mix(rgb[0],rgb[1],transparent?1:2,1);
                rgb[3]=transparent?0:Mix(rgb[0],rgb[1],1,2);
                uint codes=BitConverter.ToUInt32(p,o+4);
                ulong mask=BitConverter.ToUInt64(p,start);
                if(fmt==4) {
                    mask>>=16;
                    alpha[0]=p[start];alpha[1]=p[start+1];
                    int steps=alpha[0]>alpha[1]?7:5;
                    alpha[6]=0;alpha[7]=255;
                    for(int k=1;k<steps;k++)alpha[k+1]=((steps-k)*alpha[0]+k*alpha[1])/steps;
                }
                for(int j=0;j<4 && y*4+j<h;j++) for(int i=0;i<4 && x*4+i<w;i++) {
                    int k=j*4+i;
                    int c=(int)(codes>>(2*k))&3;
                    int opacity=fmt==4?alpha[(int)(mask>>(3*k))&7]:
                                fmt==6?(((int)(mask>>(4*k)))&15)*17:
                                (transparent && c==3?0:255);
                    dest[(y*4+j)*w+4*x+i]=rgb[c]|opacity<<24;
                }
            }
        });
        return dest;
    }
    internal static BitmapSource Standard(byte[] bytes) {
        using(var stream=new MemoryStream(bytes,false)) {
            var dec=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnDemand);
            var frame=dec.Frames[0];
            int w=frame.PixelWidth,h=frame.PixelHeight;
            CheckSize(w,h);
            BitmapSource b=frame;
            if(frame.Format!=PixelFormats.Bgra32)b=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
            int[] pixels=new int[w*h]; b.CopyPixels(pixels,w*4,0);
            return FromArray(w,h,pixels);
        }
    }
    internal static BitmapSource FromArray(int w,int h,int[] pixels) {
        BitmapSource result=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
        result.Freeze();return result;
    }
    static string Tag(BinaryReader r) {
        string s=Encoding.ASCII.GetString(r.ReadBytes(8));
        if(r.ReadByte()!=0)throw new InvalidDataException("无效的纹理头。");
        return s;
    }
    public static BitmapSource Read(BinaryReader r,long end,bool tex) {
        if(!tex) {
            long size=end-r.BaseStream.Position;
            if(size<1 || size>MaxBytes) throw new InvalidDataException("图片文件大小异常。");
            return Standard(r.ReadBytes((int)size));
        }
        if(!Tag(r).StartsWith("TEXV") || !Tag(r).StartsWith("TEXI"))throw new InvalidDataException("无法识别 TEX 头。");
        int fmt=r.ReadInt32(),flags=r.ReadInt32();
        r.ReadInt32();r.ReadInt32();
        if((flags&64)!=0)r.ReadInt32();
        int pw=r.ReadInt32(),ph=r.ReadInt32();r.ReadInt32();
        string tag=Tag(r);
        int v;
        if(!tag.StartsWith("TEXB") || !int.TryParse(tag.Substring(4),out v) || v<1 || v>4)
            throw new NotSupportedException("暂不支持这个 TEX 版本。");
        if(r.ReadInt32()<1)throw new InvalidDataException("空纹理。");
        int fileFormat=v>=3?r.ReadInt32():-1;
        if(v>=4 && r.ReadInt32()!=0) throw new NotSupportedException("该图层是视频，无法作为静态纹理提取。");
        if(r.ReadInt32()<1)throw new InvalidDataException("纹理缺少图像。");
        int w=r.ReadInt32(),h=r.ReadInt32();
        CheckSize(w,h);
        if((flags&64)!=0)r.ReadInt32();
        int packed=v>=2?r.ReadInt32():0, raw=v>=2?r.ReadInt32():0, n=r.ReadInt32();
        if(n<=0 || n>MaxBytes || r.BaseStream.Position+n>end)throw new InvalidDataException("纹理数据长度异常。");
        byte[] p=r.ReadBytes(n);
        if(p.Length!=n)throw new EndOfStreamException();
        if(packed==1)p=Unpack(p,raw);
        else if(packed!=0)throw new NotSupportedException("不支持该纹理压缩方式。");
        BitmapSource result;
        if(fileFormat>=0)result=Standard(p);
        else result=FromArray(w,h,Pixels(p,w,h,fmt));
        if(pw>0 && ph>0 && pw<=result.PixelWidth && ph<=result.PixelHeight &&
           (pw!=result.PixelWidth || ph!=result.PixelHeight) && (flags&4)==0) {
            result=new CroppedBitmap(result,new Int32Rect(0,0,pw,ph));result.Freeze();
        }
        return result;
    }
}
}
