using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Wallpaper {
internal class Resource {
    public string File,Name;
    public long Start,Length;
    public BinaryReader Reader() {
        var f=new FileStream(File,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(Start<0 || Length<0 || Start+Length>f.Length) {f.Dispose();throw new InvalidDataException("源文件已改变，请重新打开。");}
        f.Position=Start;
        return new BinaryReader(f);
    }
    public BitmapSource Load() {
        using(var r=Reader())return Codec.Read(r,Start+Length,Name.EndsWith(".tex",StringComparison.OrdinalIgnoreCase));
    }
    public Map Json(){
        if(Length>16*1024*1024) return null;
        using(var r=Reader()){
            var s=Encoding.UTF8.GetString(r.ReadBytes((int)Length)).TrimStart('\uFEFF');
            return new JavaScriptSerializer {MaxJsonLength=16777216,RecursionLimit=96}.DeserializeObject(s) as Map;
        }
    }
    public static Resource Local(string path) {
        return new Resource {File=path,Name=Path.GetFileName(path),Length=new FileInfo(path).Length};
    }
}
internal class Layer {
    public Resource Source;
    public string Name;
    public double X,Y,W,H,ScaleX,ScaleY,Angle,Opacity;
}
internal class Choice {
    public Resource R;
    public string Label;
    public long Priority;
    public List<Layer> Stack;
    public int Width,Height;
    public override string ToString(){return Label;}
    public BitmapSource Load() {
        if(Stack==null)return R.Load();
        Codec.CheckSize(Width,Height);
        var dst=new RenderTargetBitmap(Width,Height,96,96,PixelFormats.Pbgra32);
        foreach(var layer in Stack) {
            var b=layer.Source.Load();
            var visual=new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
            using(var g=visual.RenderOpen()){
                double w=layer.W>0?layer.W:b.PixelWidth, h=layer.H>0?layer.H:b.PixelHeight;
                g.PushTransform(new TranslateTransform(layer.X,Height-layer.Y));
                g.PushTransform(new RotateTransform(-layer.Angle));
                g.PushTransform(new ScaleTransform(layer.ScaleX,layer.ScaleY));
                g.PushOpacity(layer.Opacity);
                g.DrawImage(b,new Rect(-w/2,-h/2,w,h));
                g.Pop();g.Pop();g.Pop();g.Pop();
            }
            dst.Render(visual);
        }
        dst.Freeze();return dst;
    }
}
internal class Project {
    public string Name,PathName;
    public List<Choice> Items=new List<Choice>();
    readonly Dictionary<string,Resource> table=new Dictionary<string,Resource>(StringComparer.OrdinalIgnoreCase);
    string looseRoot;
    static readonly string[] extensions={".tex",".png",".jpg",".jpeg",".bmp",".tiff",".tif",".webp",".gif"};
    static string Norm(string s) {
        s=(s??"").Replace('\\','/');
        while(s.StartsWith("./"))s=s.Substring(2);
        return s;
    }
    static object Get(Map obj,string key) {
        object x;
        if(obj==null || !obj.TryGetValue(key,out x))return null;
        var sub=x as Map;
        return sub!=null && sub.ContainsKey("value")?sub["value"]:x;
    }
    static string Str(Map m,string key) {return Convert.ToString(Get(m,key),CultureInfo.InvariantCulture)??"";}
    static double Number(Map m,string key,int index,double val){
        string[] parts=Str(m,key).Split(new[]{' ','\t',','},StringSplitOptions.RemoveEmptyEntries);
        double d;
        return parts.Length>index && Double.TryParse(parts[index],NumberStyles.Float,CultureInfo.InvariantCulture,out d) &&
            !Double.IsNaN(d) && Math.Abs(d)<1000000?d:val;
    }
    static object[] Arr(Map m,string key){return Get(m,key) as object[]??new object[0];}
    static bool ImageName(string s){return extensions.Any(e=>s.EndsWith(e,StringComparison.OrdinalIgnoreCase));}
    static string InFolder(string root,string rel) {
        if(string.IsNullOrWhiteSpace(rel) || rel.IndexOfAny(new[]{':','\0','*','?','"','<','>','|'})>=0)return null;
        string path=root;
        foreach(string part in Norm(rel).Split('/')) {
            if(part.Length==0 || part=="." || part==".." || part.EndsWith(".") || part.EndsWith(" "))return null;
            path=Path.Combine(path,part);
            if(!File.Exists(path) && !Directory.Exists(path))return null;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return null;
        }
        return File.Exists(path)?path:null;
    }
    Resource Find(string name) {
        name=Norm(name);
        Resource r;
        if(table.TryGetValue(name,out r))return r;
        if(looseRoot!=null && (ImageName(name) || name.EndsWith(".json",StringComparison.OrdinalIgnoreCase))) {
            var p=InFolder(looseRoot,name);
            if(p!=null){r=Resource.Local(p);r.Name=name;table[name]=r;return r;}
        }
        return null;
    }
    Map ReadMap(string name) {
        try{
            if(!name.EndsWith(".json",StringComparison.OrdinalIgnoreCase))return null;
            var r=Find(name);return r==null?null:r.Json();
        }catch(Exception){return null;}
    }
    Resource Texture(string name) {
        name=Norm(name);
        if(name.Length==0)return null;
        foreach(var stem in new[]{"materials/"+name,name}) {
            Resource r;
            if(ImageName(stem) && (r=Find(stem))!=null)return r;
            foreach(string ext in extensions)if((r=Find(stem+ext))!=null)return r;
        }
        return null;
    }
    static string Text(BinaryReader br) {
        int n=br.ReadInt32();
        if(n<1 || n>8192)throw new InvalidDataException("无效的 PKG 文件索引。");
        byte[] b=br.ReadBytes(n);
        if(b.Length!=n)throw new EndOfStreamException();
        return Encoding.UTF8.GetString(b).TrimEnd('\0');
    }
    void OpenPackage(string path) {
        using(var br=Resource.Local(path).Reader()) {
            if(!Text(br).StartsWith("PKGV"))throw new InvalidDataException("这个文件不是 Wallpaper Engine 场景包。");
            int n=br.ReadInt32();
            if(n<1 || n>150000)throw new InvalidDataException("PKG 文件目录无效。");
            for(int i=0;i<n;i++) {
                if(br.BaseStream.Position>64*1024*1024)throw new InvalidDataException("包索引过大。");
                string s=Norm(Text(br));
                var part=new Resource {File=path,Name=s,Start=br.ReadUInt32(),Length=br.ReadUInt32()};
                table[s]=part;
            }
            foreach(var r in table.Values){
                r.Start+=br.BaseStream.Position;
                if(r.Start+r.Length>br.BaseStream.Length)throw new InvalidDataException("场景包不完整，请检查文件是否已下载完成。");
            }
        }
    }
    static bool Auxiliary(string name) {
        string s="/"+name.ToLowerInvariant();
        return new[]{"/masks/","/mask/","/effects/","/particles/","/lut/","/util/","/shaders/","/normalmap","/opacity_mask","/preview."}.Any(s.Contains);
    }
    void Collect(Map scene) {
        var projection=Get(Get(scene,"general") as Map,"orthogonalprojection") as Map;
        int w=(int)Number(projection,"width",0,0),h=(int)Number(projection,"height",0,0);
        var layers=new List<Layer>();
        var seen=new HashSet<Resource>();
        bool simple=true;
        foreach(var x in Arr(scene,"objects").OfType<Map>()) {
            string image=Str(x,"image");
            if(image=="" || Str(x,"visible").Equals("false",StringComparison.OrdinalIgnoreCase))continue;
            Map model=ReadMap(image);
            Map material=ReadMap(Str(model,"material"));
            Map pass=Arr(material,"passes").FirstOrDefault() as Map;
            string texture=Arr(pass,"textures").FirstOrDefault() as string;
            var r=Texture(texture)??Texture(image);
            if(r==null){simple=false;continue;}
            double a=Number(x,"alpha",0,1);
            if(a<=0)continue;
            if(Get(x,"parent")!=null || Str(pass,"blending")=="additive")simple=false;
            var l=new Layer {Source=r,Name=Str(x,"name"),X=Number(x,"origin",0,w/2.0),Y=Number(x,"origin",1,h/2.0),
                W=Number(x,"size",0,0),H=Number(x,"size",1,0),ScaleX=Number(x,"scale",0,1), ScaleY=Number(x,"scale",1,1),
                Angle=Number(x,"angles",2,0)*180/Math.PI,Opacity=Math.Min(1,a)};
            layers.Add(l);
            if(seen.Add(r)){
                string s=l.Name.Length>0?l.Name:Path.GetFileNameWithoutExtension(r.Name);
                long size=(long)Math.Min(1000000000,Math.Abs(l.W*l.H*l.ScaleX*l.ScaleY));
                Items.Add(new Choice {R=r,Label=s,Priority=10000000000L+size});
            }
        }
        foreach(var r in table.Values) {
            if(!ImageName(r.Name) || !seen.Add(r) || Auxiliary(r.Name))continue;
            long score=Math.Min(r.Length,9000000000L);
            if(r.Name.ToLowerInvariant().Contains("background"))score+=200000000L;
            Items.Add(new Choice{R=r,Label=Path.GetFileNameWithoutExtension(r.Name),Priority=score});
        }
        Items=Items.OrderByDescending(c=>c.Priority).ToList();
        if(simple && layers.Count>1 && layers.Count<=24 && w>0 && h>0 && w<=16384 && h<=16384 && (long)w*h<=48000000) {
            Items.Insert(0,new Choice {Stack=layers,Width=w,Height=h,Label="静态合成 · "+layers.Count+" 个图层"});
        }
    }
    public static Project Open(string input) {
        var p=new Project();
        string path=Path.GetFullPath(input);
        if(Directory.Exists(path)) {
            string first=InFolder(path,"scene.pkg")??InFolder(path,"project.json")??InFolder(path,"scene.json");
            if(first==null)throw new FileNotFoundException("请拖入单个壁纸的文件夹，里面需要有 scene.pkg 或 project.json。");
            path=first;
        }
        if(!File.Exists(path))throw new FileNotFoundException("找不到选中的文件。");
        string root=Path.GetDirectoryName(path),ext=Path.GetExtension(path).ToLowerInvariant();
        p.PathName=path;p.Name=Path.GetFileNameWithoutExtension(path);
        if(ImageName(path)) {
            p.Items.Add(new Choice {R=Resource.Local(path),Label=p.Name});
            return p;
        }
        if(ext!=".pkg" && ext!=".json")throw new NotSupportedException("请打开 scene.pkg、project.json、场景文件夹或图片。");
        string sceneName="scene.json";
        string meta=ext==".json"?path:InFolder(root,"project.json");
        Map m=null;
        if(meta!=null)try{m=Resource.Local(meta).Json();}catch(Exception){}
        string title=Str(m,"title").Trim();
        if(title!="")p.Name=title;
        else if(p.Name=="scene" || p.Name=="project")p.Name=new DirectoryInfo(root).Name;
        string entry=Norm(Str(m,"file"));
        if(entry.EndsWith(".json",StringComparison.OrdinalIgnoreCase))sceneName=entry;
        string package=ext==".pkg"?path:null;
        if(ext==".json") {
            if(ImageName(entry) && InFolder(root,entry)!=null) {
                p.Items.Add(new Choice {R=Resource.Local(InFolder(root,entry)),Label=p.Name});return p;
            }
            if(entry.EndsWith(".pkg",StringComparison.OrdinalIgnoreCase))package=InFolder(root,entry);
            if(package==null)package=InFolder(root,"scene.pkg")??InFolder(root,Path.GetFileNameWithoutExtension(path)+".pkg");
            if(package==null) {
                var candidates=Directory.EnumerateFiles(root,"*.pkg",SearchOption.TopDirectoryOnly).Take(2).ToArray();
                if(candidates.Length==1 && (File.GetAttributes(candidates[0])&FileAttributes.ReparsePoint)==0 &&
                  Str(m,"type").Equals("scene",StringComparison.OrdinalIgnoreCase))package=candidates[0];
            }
        }
        if(package!=null)p.OpenPackage(package);else p.looseRoot=root;
        Map scene=package==null && Get(m,"objects")!=null?m:p.ReadMap(sceneName)??p.ReadMap("scene.json");
        p.Collect(scene);
        if(p.Items.Count==0)throw new InvalidDataException(package==null?
            "这份 JSON 没有关联的原图。请将 scene.pkg 和 project.json 放在同一文件夹，或直接打开 scene.pkg。":
            "场景包中没有找到可用的静态主图。视频、网页和纯特效壁纸暂不支持。");
        return p;
    }
}
}
