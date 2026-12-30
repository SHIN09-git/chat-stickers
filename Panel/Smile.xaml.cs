using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ChatStickers;

public partial class Smile:Window {
    record Placement(bool Enabled=true,double? X=null,double? Bottom=null);
    readonly DispatcherTimer timer;
    readonly Picker picker;
    readonly string prefs;
    readonly IntPtr hwnd;
    Placement settings=new();
    IntPtr host;
    Rect frame=Rect.Empty, rect=Rect.Empty, slot=Rect.Empty;
    long nextScan;
    double scale=1;
    bool scanning, moving, disposed;
    Point? origin;
    Rect initial;
    IntPtr observed;
    bool verified;
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]static extern IntPtr GetStyle(IntPtr target,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")]static extern IntPtr SetStyle(IntPtr target,int index,IntPtr value);
    internal bool Enabled=>settings.Enabled;
    internal bool Manual=>settings.X.HasValue;
    string lastMode="";
    void Mode(string mode){
        if(lastMode==mode)return;
        lastMode=mode;
#if !DEBUG
        // Only the launch mode is saved, never labels or positions of host controls.
        try{File.WriteAllText(Path.Combine(Path.GetDirectoryName(prefs)!,"session.txt"),Environment.ProcessId+"\n"+mode);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
#endif
    }
    internal Smile(Picker parent,string home){
        picker=parent; prefs=Path.Combine(home,"button.json");
        if(File.Exists(prefs)){
            try{settings=JsonSerializer.Deserialize<Placement>(File.ReadAllText(prefs))??new();}
            catch(Exception e)when(e is IOException or JsonException or UnauthorizedAccessException){}
        }
        InitializeComponent();
        hwnd=new WindowInteropHelper(this).EnsureHandle();
        // A click on the launcher must keep the actual chat window as the paste target.
        SetStyle(hwnd,-20,new IntPtr(GetStyle(hwnd,-20).ToInt64()|0x08000000L|0x80L));
        HwndSource.FromHwnd(hwnd).AddHook(NoFocus);
        timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(160)};
        timer.Tick+=(_,_)=>Track();
        timer.Start();
    }
    static IntPtr NoFocus(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0x21){handled=true;return new IntPtr(3);}return IntPtr.Zero;
    }
    internal void Stop(){disposed=true;timer.Stop();Hide();}
    internal void ResetAnchor(){
        settings=new(true);slot=Rect.Empty;nextScan=0;Save();Track();
    }
    internal void Toggle(bool value){
        settings=settings with{Enabled=value};Save();Mode(value?"表情按钮":"托盘入口");Track();
    }
    void Save(){
        try{TagStore.WriteJson(prefs,settings);}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            picker.Status.Text="按钮位置暂时无法保存";
        }
    }
    void Track(){
        if(disposed)return;
        var target=Desktop.GetForegroundWindow();
        if(target!=observed){
            observed=target;
            verified=target!=IntPtr.Zero&&target!=hwnd&&Desktop.IsCodex(target);
        }
        if(picker.IsVisible || !settings.Enabled || !verified){
            if(IsVisible){Hide();origin=null;moving=false;}
            return;
        }
        var bounds=Anchor.Client(target);
        if(bounds.IsEmpty){if(IsVisible)Hide();return;}
        if(origin!=null)return;
        if(host!=target||bounds!=frame){
            if(host==target && bounds.Size==frame.Size && !slot.IsEmpty)
                slot.Offset(bounds.Left-frame.Left,bounds.Top-frame.Top);
            else slot=Rect.Empty;
            frame=bounds;host=target;scale=Anchor.Scale(target);nextScan=0;
        }
        if(!Manual&&!scanning&&Environment.TickCount64>=nextScan)_=MeasureAnchor(target,bounds,scale);
        if(Manual)Mode("表情按钮 · 自定位置");
        var center=Manual?new Point(frame.X+frame.Width*settings.X!.Value,frame.Bottom-(settings.Bottom??82)*scale):
            new Point(frame.Right-(30+Anchor.ContextGap)*scale,frame.Bottom-96*scale);
        var desired=!Manual&&!slot.IsEmpty?slot:Anchor.Clamp(frame,center,scale);
        if(rect!=desired || !IsVisible)DisplayAt(desired);
    }
    async Task MeasureAnchor(IntPtr target,Rect bounds,double dpi){
        scanning=true;
        try{
            var result=await Task.Run(()=>Anchor.Find(target,bounds,dpi));
            if(disposed||target!=host||bounds!=frame||Manual)return;
            slot=result;
            if(settings.Enabled)Mode(slot.IsEmpty?"表情按钮 · 可拖动":"表情按钮 · 已定位到模型选择器左侧");
            nextScan=Environment.TickCount64+(slot.IsEmpty?8500:3600);
        }finally{scanning=false;}
        Track();
    }
    internal void DisplayAt(Rect box){
        rect=box;
        Anchor.Place(hwnd,box);
        if(!IsVisible){Show();Anchor.Place(hwnd,box);}
    }
    static Point CursorPoint(){
        var pos=System.Windows.Forms.Cursor.Position;
        return new Point(pos.X,pos.Y);
    }
    void Pressed(object sender,MouseButtonEventArgs e){
        if(Desktop.GetForegroundWindow()!=host || !Desktop.IsCodex(host))return;
        origin=CursorPoint();initial=rect;moving=false;
        ((UIElement)sender).CaptureMouse();e.Handled=true;
    }
    void Moved(object sender,MouseEventArgs e){
        if(origin is not Point start || e.LeftButton!=MouseButtonState.Pressed)return;
        var delta=CursorPoint()-start;
        if(!moving&&delta.Length<4*scale)return;
        moving=true;
        var p=new Point(initial.Left+initial.Width/2,initial.Top+initial.Height/2)+delta;
        DisplayAt(Anchor.Clamp(frame,p,scale));
    }
    void Lost(object sender,MouseEventArgs e){origin=null;moving=false;}
    void Released(object sender,MouseButtonEventArgs e){
        if(origin==null)return;
        bool dragged=moving;
        origin=null;moving=false;
        ((UIElement)sender).ReleaseMouseCapture();e.Handled=true;
        if(dragged){Remember(rect,frame,scale);return;}
        if(Desktop.GetForegroundWindow()==host && Desktop.IsCodex(host)){
            Hide();picker.Open(true,rect);
        }
    }
    internal void Remember(Rect where,Rect within,double dpi){
        settings=new(true,(where.Left+where.Width/2-within.Left)/within.Width,(within.Bottom-where.Top-where.Height/2)/dpi);
        Mode("表情按钮 · 自定位置");
        Save();
    }
}
