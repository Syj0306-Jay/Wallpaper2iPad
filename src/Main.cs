using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("壁纸取图")]
[assembly: AssemblyDescription("Wallpaper Engine 静态图导出 · iPad Pro 11")]
[assembly: AssemblyProduct("壁纸取图")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Wallpaper {
internal sealed class Editor {
    internal readonly Window Window;
    internal readonly Frame F=new Frame();
    internal BitmapSource Image;
    internal Project Current;
    readonly Canvas view;
    readonly Border paper;
    readonly System.Windows.Controls.Image photo;
    readonly Grid stage;
    readonly TextBox wide,high;
    readonly ComboBox layers;
    readonly Slider zoom;
    readonly TextBlock status;
    readonly RadioButton[] sizes;
    readonly CheckBox guides;
    bool changing,busy,drag;
    double startX,startY,deltaW,deltaH;
    Point mouse;
    int picked=-1,mode=0;
    string lastDir="";
    internal T UI<T>(string name) where T:class{return (T)Window.FindName(name);}
    TextBlock Label(string name) {return UI<TextBlock>(name);}
    Button Btn(string name){return UI<Button>(name);}
    RadioButton Option(string name){return UI<RadioButton>(name);}
    void Show(string name,bool visible){UI<UIElement>(name).Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
    internal Editor() {
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) Window=(Window)XamlReader.Load(s);
        Window.Icon=(ImageSource)Window.Resources["Logo"];
        Window.MaxHeight=Double.PositiveInfinity;
        Window.MinHeight=Math.Min(Window.MinHeight,SystemParameters.WorkArea.Height-8);
        Window.MinWidth=Math.Min(Window.MinWidth,SystemParameters.WorkArea.Width-8);
        Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height-12);
        Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width-12);
        view=UI<Canvas>("Viewport");paper=UI<Border>("Paper");photo=UI<System.Windows.Controls.Image>("Photo");stage=UI<Grid>("Stage");
        wide=UI<TextBox>("WidthBox");high=UI<TextBox>("HeightBox");layers=UI<ComboBox>("LayerList");zoom=UI<Slider>("Zoom");
        status=Label("Status");guides=UI<CheckBox>("SafeCheck");
        sizes=Enumerable.Range(0,7).Select(i=>Option("P"+i)).ToArray();
        for(int i=0;i<sizes.Length;i++){
            int index=i;
            sizes[i].Click+=delegate{if(!changing)Preset(index);};
        }
        for(int i=0;i<3;i++){
            int k=i;
            Option("Fit"+i).Checked+=delegate{F.Fit=k;Refresh();};
        }
        Option("Jpg").Checked+=delegate{F.Jpeg=true;Refresh();};
        Option("Png").Checked+=delegate{F.Jpeg=false;Refresh();};
        foreach(TextBox box in new[]{wide,high}) {
            box.TextChanged+=delegate{
                if(changing)return;
                mode=6;sizes[mode].IsChecked=true;
                int.TryParse(wide.Text,out F.W);int.TryParse(high.Text,out F.H);
                Refresh();
            };
            box.GotKeyboardFocus+=delegate{box.SelectAll();};
            box.PreviewMouseLeftButtonDown+=(sender,e)=>{if(!box.IsKeyboardFocused){e.Handled=true;box.Focus();}};
            box.PreviewTextInput+=(sender,e)=>e.Handled=e.Text.Any(c=>c<'0'||c>'9');
        }
        Btn("Swap").Click+=delegate{
            if(!F.Valid)return;
            int n=mode==0?1:mode==1?0:mode==4?5:mode==5?4:mode==2?2:6;
            Dimensions(n,F.H,F.W);Center();
        };
        Btn("Open").Click+=delegate{Choose();};Btn("Pick").Click+=delegate{Choose();};
        Btn("Save").Click+=delegate{Save();};Btn("Center").Click+=delegate{Center();};
        Btn("Reset").Click+=delegate{Option("Png").IsChecked=true;Option("Fit0").IsChecked=true;guides.IsChecked=true;Preset(0);};
        guides.Checked+=delegate{Refresh();};guides.Unchecked+=delegate{Refresh();};
        zoom.ValueChanged+=delegate{F.Zoom=zoom.Value;Refresh();};
        stage.SizeChanged+=delegate{Refresh();};
        layers.SelectionChanged+=delegate{if(!changing && layers.SelectedIndex>=0 && layers.SelectedIndex!=picked)ChangeLayer(layers.SelectedIndex);};
        view.MouseLeftButtonDown+=(sender,e)=>{
            if(Image==null || F.Fit!=0 || busy)return;
            if(e.ClickCount>=2){Center();return;}
            startX=F.X;startY=F.Y;
            deltaW=view.Width-photo.Width;deltaH=view.Height-photo.Height;
            mouse=e.GetPosition(view);drag=true;view.CaptureMouse();
            RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.LowQuality);
        };
        view.MouseMove+=(sender,e)=>{
            if(!drag)return;
            Vector d=e.GetPosition(view)-mouse;
            if(deltaW<-.01)F.X=Clamp(startX+d.X/deltaW);
            if(deltaH<-.01)F.Y=Clamp(startY+d.Y/deltaH);
            Refresh();
        };
        view.LostMouseCapture+=delegate{drag=false;RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.HighQuality);};
        view.MouseLeftButtonUp+=delegate{if(drag)view.ReleaseMouseCapture();};
        view.MouseWheel+=(sender,e)=>{if(F.Fit==0)zoom.Value+=Math.Sign(e.Delta)*0.05;};
        Window.PreviewDragOver+=(sender,e)=>{
            bool ok=!busy && e.Data.GetDataPresent(DataFormats.FileDrop);
            e.Effects=ok?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;Show("DragBox",ok);
        };
        Window.DragLeave+=delegate{Show("DragBox",false);};
        Window.PreviewDrop+=(sender,e)=>{
            Show("DragBox",false);
            if(!busy && e.Data.GetDataPresent(DataFormats.FileDrop)){
                string[] paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths!=null && paths.Length>0)LoadPath(paths.FirstOrDefault(s=>s.EndsWith(".pkg",StringComparison.OrdinalIgnoreCase))??paths[0]);
                e.Handled=true;
            }
        };
        Window.PreviewKeyDown+=(sender,e)=>{
            if(busy)return;
            if(Keyboard.Modifiers==ModifierKeys.Control) {
                if(e.Key==Key.O){Choose();e.Handled=true;}
                if(e.Key==Key.S && Btn("Save").IsEnabled){Save();e.Handled=true;}
                if(e.Key==Key.D0){Center();e.Handled=true;}
            }
        };
        Window.Closing+=(s,e)=>{if(busy && Label("BusyText").Text.Contains("保存"))e.Cancel=true;};
        Preset(0);
    }
    static double Clamp(double v){return Math.Max(0,Math.Min(1,v));}
    void Dimensions(int n,int w,int h) {
        changing=true;mode=n;sizes[n].IsChecked=true;
        F.W=w;F.H=h;wide.Text=w.ToString();high.Text=h.ToString();
        changing=false;
    }
    internal void Preset(int n) {
        int[] ws={2420,1668,2420,Image==null?2420:Image.PixelWidth,1920,1080,F.W};
        int[] hs={1668,2420,2420,Image==null?1668:Image.PixelHeight,1080,1920,F.H};
        Dimensions(n,ws[n],hs[n]);Center();
        if(n==6)wide.Focus();
    }
    void Center(){F.X=F.Y=0.5;zoom.Value=1;Refresh();}
    void Note(string message,bool error) {
        status.Text=message;status.ToolTip=message;
        status.Foreground=error?new SolidColorBrush(Color.FromRgb(173,72,30)):(Brush)Window.Resources["Muted"];
    }
    internal void Refresh(){
        if(changing)return;
        bool active=Image!=null && F.Valid;
        bool square=mode==2;
        Btn("Save").IsEnabled=active && !busy;
        Btn("Swap").IsEnabled=F.Valid;
        sizes[3].IsEnabled=Image!=null;
        Show("Empty",Image==null);Show("Paper",active);Show("Viewport",active);
        Show("Toolbar",active);Show("Tip",!active);
        Show("SafeCheck",square);Show("MoveTip",!square);Show("Guide",square && guides.IsChecked==true);
        Show("Magnify",F.Fit==0);Show("Center",F.Fit==0);
        Label("Tip").Text=Image==null?"只读取所选壁纸，在本机生成一张静态图片。":"请调整输出尺寸";
        if(!F.Valid){Note("每边 1–16384 像素，图片不超过 6400 万像素",true);return;}
        if(!active){Note("导入壁纸后即可导出",false);return;}
        view.Cursor=F.Fit==0?Cursors.Hand:Cursors.Arrow;
        Label("ZoomText").Text=Math.Round(F.Zoom*100)+"%";
        Label("MoveTip").Text=F.Fit==0?"拖动取景  ·  滚轮缩放":"保留整张原图";
        Rect r=F.Bounds(Image);
        bool upscale=r.Width>Image.PixelWidth+0.5;
        string note=F.W+" × "+F.H+"  ·  "+(F.Jpeg?"JPG":"PNG");
        if(upscale)note+="  ·  放大至 "+Math.Round(100*r.Width/Image.PixelWidth)+"%";
        else if(square)note+="  ·  参考线不会导出";
        Note(note,false);
        double scale=Math.Min((stage.ActualWidth-44)/F.W,(stage.ActualHeight-44)/F.H);
        if(scale<=0)return;
        paper.Width=view.Width=F.W*scale;paper.Height=view.Height=F.H*scale;
        paper.Background=F.Fit==2?Brushes.Black:Brushes.White;
        photo.Width=r.Width*scale;photo.Height=r.Height*scale;
        Canvas.SetLeft(photo,r.X*scale);Canvas.SetTop(photo,r.Y*scale);
        var guide=UI<System.Windows.Shapes.Rectangle>("Guide");
        guide.Width=guide.Height=view.Width*Frame.Safe;
        Canvas.SetLeft(guide,(view.Width-guide.Width)/2);Canvas.SetTop(guide,(view.Height-guide.Height)/2);
    }
    internal void SetImage(Project p,int index,BitmapSource image) {
        changing=true;
        Current=p;Image=image;photo.Source=image;picked=index;
        layers.ItemsSource=p.Items;layers.SelectedIndex=index;layers.ToolTip=p.Items[index].Label;
        Show("Layers",p.Items.Count>1);
        Label("Title").Text=p.Name;
        Label("Title").ToolTip=p.Name+"\n"+p.PathName;
        Label("SourceSize").Text=image.PixelWidth+" × "+image.PixelHeight;
        changing=false;
        if(mode==3)Preset(mode);else Center();
    }
    void Busy(string label) {
        busy=label!=null;Show("BusyCover",busy);Label("BusyText").Text=label??"";
        Refresh();
    }
    static Task<T> Background<T>(Func<T> f){
        var task=new TaskCompletionSource<T>();
        var thread=new Thread(new ThreadStart(delegate{
            try{task.SetResult(f());}
            catch(Exception ex){task.SetException(ex);}
            finally {
                var d=System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread);
                if(d!=null && !d.HasShutdownStarted)d.InvokeShutdown();
            }
        }));
        thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();return task.Task;
    }
    void Warn(string title,Exception ex){
        string why=ex.Message;
        if(ex is EndOfStreamException)why="文件不完整，请重新选择已下载的场景包。";
        if(ex is OutOfMemoryException)why="图像过大，请改用较小的图片或输出尺寸。";
        MessageBox.Show(Window,why,title,MessageBoxButton.OK,MessageBoxImage.Information);
    }
    internal static Tuple<Project,int,BitmapSource> ReadFirst(string path){
        Project p=Project.Open(path);
        Exception first=null;
        for(int i=0;i<Math.Min(12,p.Items.Count);i++){
            try{return Tuple.Create(p,i,p.Items[i].Load());}
            catch(Exception ex){if(first==null)first=ex;if(ex is OutOfMemoryException)break;}
        }
        throw new InvalidDataException("无法读取可用的静态图片。\n"+(first==null?"":first.Message));
    }
    internal async void LoadPath(string path){
        if(busy)return;Busy("正在读取壁纸…");
        try {
            var result=await Background(()=>ReadFirst(path));
            SetImage(result.Item1,result.Item2,result.Item3);
        }catch(Exception ex){Warn("无法打开壁纸",ex);}finally{Busy(null);}
    }
    async void ChangeLayer(int index){
        if(busy)return;Busy("正在读取图层…");
        try {
            var b=await Background(()=>Current.Items[index].Load());
            SetImage(Current,index,b);
        }catch(Exception ex){changing=true;layers.SelectedIndex=picked;changing=false;Warn("无法打开该图层",ex);}
        finally{Busy(null);}
    }
    void Choose(){
        if(busy)return;
        var dialog=new OpenFileDialog{Title="选择一份壁纸",Multiselect=false,CheckFileExists=true,
            Filter="壁纸文件|*.pkg;*.json;*.tex;*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff|Wallpaper Engine|*.pkg;*.json;*.tex|图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp"};
        if(dialog.ShowDialog(Window)==true)LoadPath(dialog.FileName);
    }
    async void Save(){
        if(busy || Image==null || !F.Valid)return;
        var format=F.Jpeg?".jpg":".png";
        string raw=new string(Current.Name.Where(c=>!Path.GetInvalidFileNameChars().Contains(c)).Take(65).ToArray()).Trim(' ','.');
        if(raw=="")raw="壁纸";
        string suffix=mode==0?"_iPad横屏":mode==1?"_iPad竖屏":mode==2?"_iPad通用":"";
        string suggested=raw+suffix+"_"+F.W+"x"+F.H+format;
        var dialog=new SaveFileDialog{
            Title="导出一张静态壁纸",FileName=suggested,Filter=F.Jpeg?"JPEG 图片|*.jpg;*.jpeg":"PNG 图片|*.png",
            DefaultExt=format,AddExtension=true,OverwritePrompt=true,InitialDirectory=lastDir!=""?lastDir:Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)};
        if(dialog.ShowDialog(Window)!=true)return;
        string path=dialog.FileName,ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext!=format && !(F.Jpeg && ext==".jpeg")){
            MessageBox.Show(Window,"文件后缀应为 "+format+"，请重新保存。","图片格式");return;
        }
        if(Current.Items.Any(item=>item.R!=null && path.Equals(item.R.File,StringComparison.OrdinalIgnoreCase))){
            MessageBox.Show(Window,"请使用新的文件名，保留原始图片。","保留原图");return;
        }
        Frame spec=F.Copy();
        var source=Image;bool replace=File.Exists(path);bool saved=false;
        Busy("正在保存图片…");
        try {
            await Background(()=>{spec.Save(source,path,replace);return true;});
            lastDir=Path.GetDirectoryName(path);saved=true;
        }catch(Exception ex){Warn("保存失败",ex);}finally{Busy(null);}
        if(saved){Note("已保存到 "+path,false);status.ToolTip=path;}
    }
}
internal class App {
    [STAThread] public static int Main(string[] args) {
        try {
            var app=new Application();var editor=new Editor();
            if(args.Length>0)editor.Window.Loaded+=delegate{editor.LoadPath(args.FirstOrDefault(s=>s.EndsWith(".pkg",StringComparison.OrdinalIgnoreCase))??args[0]);};
            return app.Run(editor.Window);
        } catch(Exception ex) {
            MessageBox.Show(ex.GetBaseException().Message,"壁纸取图",MessageBoxButton.OK,MessageBoxImage.Warning);return 1;
        }
    }
}
}
