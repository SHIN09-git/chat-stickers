using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ChatStickers;
internal static partial class Desktop {
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr win);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int id);
    [DllImport("user32")] static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern uint SendInput(uint count,Input[] inputs,int size);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int v,int size);
    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardData {
        public ushort code,scan;
        public uint flags,time;
        public IntPtr extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MouseData {
        public int x,y;
        public uint data,flags,time;
        public IntPtr extra;
    }
    [StructLayout(LayoutKind.Explicit)]
    struct Payload {
        [FieldOffset(0)] public KeyboardData keyboard;
        [FieldOffset(0)] public MouseData mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Input {
        public uint type;
        public Payload payload;
        public Input(ushort vk,bool up=false){
            this=default;type=1;payload.keyboard.code=vk;payload.keyboard.flags=up?2u:0u;
        }
    }
#if DEBUG
    internal static int NativeSize=>Marshal.SizeOf<Input>();
    internal static IntPtr TestTarget;
#endif
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,FileShare share,IntPtr security,
        FileMode creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle handle,StringBuilder result,uint length,uint flags);

    // Packaged launchers can redirect AppData. Explorer runs outside that view, so it
    // needs the backing directory of the actual handle, not the logical input path.
    internal static string ExplorerPath(string folder){
        const uint directoryHandle=0x02000000; // FILE_FLAG_BACKUP_SEMANTICS
        using var handle=CreateFile(folder,0,FileShare.ReadWrite|FileShare.Delete,
            IntPtr.Zero,FileMode.Open,directoryHandle,IntPtr.Zero);
        if(handle.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
        var buffer=new StringBuilder(512);
        while(true){
            uint length=GetFinalPathNameByHandle(handle,buffer,(uint)buffer.Capacity,0);
            if(length==0)throw new Win32Exception(Marshal.GetLastWin32Error());
            if(length<buffer.Capacity)break;
            if(length>32768)throw new PathTooLongException();
            buffer.EnsureCapacity((int)length+1);
        }
        return ShellPath(buffer.ToString());
    }
    internal static string ShellPath(string path){
        if(path.StartsWith(@"\\?\UNC\",StringComparison.OrdinalIgnoreCase))return @"\\"+path[8..];
        if(path.StartsWith(@"\\?\",StringComparison.Ordinal) && path.Length>6 && path[5]==':')return path[4..];
        return path;
    }
    internal static ProcessStartInfo FolderCommand(string path){
        // Pass the directory as one argument, never as a program or a shell command.
        var folder=Directory.CreateDirectory(path);
        var windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if(string.IsNullOrEmpty(windows))throw new DirectoryNotFoundException();
        var command=new ProcessStartInfo(Path.Combine(windows,"explorer.exe")){
            UseShellExecute=false,WorkingDirectory=windows
        };
        command.ArgumentList.Add(ExplorerPath(folder.FullName));
        return command;
    }
    public static void RoundCorners(IntPtr hwnd) {
        int corners=2;DwmSetWindowAttribute(hwnd,33,ref corners,sizeof(int));
    }
    public static bool IsCodex(IntPtr hwnd) {
        if(hwnd==IntPtr.Zero) return false;
#if DEBUG
        return hwnd==TestTarget;
#else
        try {
            GetWindowThreadProcessId(hwnd,out var pid);
            using var process=Process.GetProcessById(pid);
            var full=process.MainModule?.FileName;
            if(full==null)return false;
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","OpenAI.Codex_");
            return full.StartsWith(folder,StringComparison.OrdinalIgnoreCase)
              && (full.EndsWith(@"\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase)
                 || full.EndsWith(@"\app\Codex.exe",StringComparison.OrdinalIgnoreCase));
        }catch(Exception ex) when (ex is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException){return false;}
#endif
    }
    internal static async Task<bool> TryPaste(IntPtr target,uint clipId,IntPtr picker=default) {
        if(target==IntPtr.Zero||!IsCodex(target))return false;
        // Foreground activation and Chromium editor focus are separate asynchronous events.
        for(int i=0;;i++){
            if(GetClipboardSequenceNumber()!=clipId)return false;
            var front=GetForegroundWindow();
            if(front==target)break;
            if((front!=IntPtr.Zero&&front!=picker)||i>=20)return false;
            await Task.Delay(20);
        }
        bool Guard()=>GetForegroundWindow()==target && GetClipboardSequenceNumber()==clipId;
        for(int i=0;ModifiersHeld();i++){
            if(i>=16||!Guard())return false;
            await Task.Delay(25);
        }
        using var timeout=new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
        try{
            var focus=Task.Run(()=>FocusComposer(target,()=>!timeout.IsCancellationRequested&&Guard()));
            if(!await focus.WaitAsync(timeout.Token))return false;
        }catch(OperationCanceledException){return false;}
        Input[] keys={new(0x11),new(0x56),new(0x56,true),new(0x11,true)};
        if(!IsCodex(target)||!Guard()||ModifiersHeld())return false;
        return SendInput(4,keys,Marshal.SizeOf<Input>())==4;
    }
    static bool ModifiersHeld()=>GetAsyncKeyState(0x11)<0 || GetAsyncKeyState(0x10)<0 ||
        GetAsyncKeyState(0x12)<0 || GetAsyncKeyState(0x5B)<0 || GetAsyncKeyState(0x5C)<0;
    public static async Task<uint> Copy(BitmapSource image) {
        // Explicit PNG preserves transparency for Chromium. Bitmap covers older paste targets.
        var obj=new DataObject();
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        var stream=new MemoryStream();
        png.Save(stream);stream.Position=0;
        obj.SetData("PNG",stream,false);
        var visual=new System.Windows.Media.DrawingVisual();
        using(var dc=visual.RenderOpen()){
            var rect=new Rect(0,0,image.PixelWidth,image.PixelHeight);
            dc.DrawRectangle(System.Windows.Media.Brushes.White,null,rect);dc.DrawImage(image,rect);
        }
        var opaque=new RenderTargetBitmap(image.PixelWidth,image.PixelHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        opaque.Render(visual);opaque.Freeze();
        obj.SetImage(opaque);
        return await Put(obj);
    }
    internal static DataObject FilePayload(string path){
        var file=Path.GetFullPath(path);
        if(!Motion.Supported(file)||!File.Exists(file))throw new FileNotFoundException();
        var data=new DataObject();
        data.SetFileDropList(new System.Collections.Specialized.StringCollection {file});
        data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)),false);
        return data;
    }
    internal static Task<uint> CopyCard(Card card)=>card.Animated
        ? Put(FilePayload(card.FileName)) : Copy(Library.Read(card.FileName,0));
    static async Task<uint> Put(DataObject obj){
        for(int i=0;;i++){
            try {Clipboard.SetDataObject(obj,true);return GetClipboardSequenceNumber();}
            catch(COMException) when(i<3){await Task.Delay(45);}
        }
    }
    public static void Center(Window win){
        var screen=System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
        var work=screen.WorkingArea;
        var h=new WindowInteropHelper(win).Handle;
        var src=HwndSource.FromHwnd(h);
        // Move to the intended display before reading its DPI.
        var tr=src.CompositionTarget.TransformFromDevice;
        var p=tr.Transform(new Point(work.Left+work.Width/2,work.Top+work.Height/2));
        win.Left=p.X-win.Width/2;
        win.Top=p.Y-win.Height/2;
        tr=src.CompositionTarget.TransformFromDevice;
        p=tr.Transform(new Point(work.Left+work.Width/2,work.Top+work.Height/2));
        win.Height=Math.Min(504,work.Height*tr.M22-16);
        win.Left=p.X-win.Width/2;win.Top=p.Y-win.Height/2;
    }
}
