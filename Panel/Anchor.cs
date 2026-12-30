using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using WF=System.Windows.Forms;

namespace ChatStickers;

// Layout is measured in physical screen pixels. UIA only supplies visible button
// labels/bounds. Never request an edit value, chat text, screenshot or input action.
internal static class Anchor {
    internal const double ContextGap=32;
    [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int L,T,R,B;}
    [StructLayout(LayoutKind.Sequential)] struct Pixel {public int X,Y;}
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr win,out NativeRect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr win,ref Pixel point);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr win);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr win);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr win);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr win,IntPtr after,int x,int y,int w,int h,uint flags);
    internal static double Scale(IntPtr hwnd)=>Math.Max(1,GetDpiForWindow(hwnd)/96.0);
    internal static Rect Client(IntPtr hwnd){
        Pixel p=default;
        if(!IsWindowVisible(hwnd)||IsIconic(hwnd)||!GetClientRect(hwnd,out var r)||!ClientToScreen(hwnd,ref p)
            ||r.R<320||r.B<240)return Rect.Empty;
        return new Rect(p.X,p.Y,r.R,r.B);
    }
    internal static void Place(IntPtr w,Rect r) =>
        SetWindowPos(w,IntPtr.Zero,(int)Math.Round(r.X),(int)Math.Round(r.Y),
                     (int)Math.Round(r.Width),(int)Math.Round(r.Height),0x14);
    internal static Rect Area(Point p){
        var wa=WF.Screen.FromPoint(new System.Drawing.Point((int)p.X,(int)p.Y)).WorkingArea;
        return new Rect(wa.Left,wa.Top,wa.Width,wa.Height);
    }
    internal static Rect PopupRect(Rect face,Rect work,double scale){
        double gap=8*scale;
        double w=Math.Min(work.Width,510*scale);
        double h=Math.Min(work.Height-2*gap,504*scale);
        double left=Math.Clamp(face.Left-36*scale,work.Left,work.Right-w);
        var y=face.Top-gap-h;
        if(y<work.Top && face.Bottom+gap+h<=work.Bottom)y=face.Bottom+gap;
        return new Rect(left,Math.Clamp(y,work.Top,work.Bottom-h),w,h);
    }
    internal static Rect Clamp(Rect frame,Point center,double scale){
        double d=Math.Round(30*scale),m=5*scale;
        return new Rect(Math.Clamp(center.X-d/2,frame.Left+m,Math.Max(frame.Left+m,frame.Right-d-m)),
            Math.Clamp(center.Y-d/2,frame.Top+m,Math.Max(frame.Top+m,frame.Bottom-d-m)),d,d);
    }
    static readonly Regex ModelLabel=new(
        @"(?:选择模型|切换模型|更改模型|模型选择|^(?:模型|model)$|(?:select|switch|change|choose|pick)[ -]+(?:a |the )?model|model[ _-]?(?:selector|switcher|picker|menu)|(?:^|\s)gpt[- ]?\d|^o[1-9](?:[-\s]|$)|^astra(?:\s|$))",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    internal static Rect Find(IntPtr target,Rect frame,double scale){
        try{
            var root=AutomationElement.FromHandle(target);
            var buttons=new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ProgressBar),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox));
            var request=new CacheRequest{AutomationElementMode=AutomationElementMode.None,TreeScope=TreeScope.Element};
            request.Add(AutomationElement.BoundingRectangleProperty);
            request.Add(AutomationElement.NameProperty);
            request.Add(AutomationElement.AutomationIdProperty);
            var items=new List<(Rect rect,bool model)>();
            using(request.Activate()){
                foreach(AutomationElement element in root.FindAll(TreeScope.Descendants,buttons)){
                    var b=element.Cached.BoundingRectangle;
                    if(b.IsEmpty || b.Width<10*scale || b.Width>360*scale || b.Height<10*scale || b.Height>70*scale ||
                       b.Top<frame.Top+frame.Height*.43 || !frame.Contains(b))continue;
                    var name=element.Cached.Name?.Trim()??"";
                    var id=element.Cached.AutomationId??"";
                    items.Add((b,(name.Length<=96&&ModelLabel.IsMatch(name))||ModelLabel.IsMatch(id)));
                }
            }
            foreach(var item in items.Where(x=>x.model).OrderByDescending(x=>x.rect.Top)){
                var b=item.rect;
                var next=Slot(frame,b,scale,items.Select(x=>x.rect));
                if(!next.IsEmpty)return next;
            }
        }catch(Exception){ /* a closed window, unavailable provider or changing UI uses the movable button */ }
        return Rect.Empty;
    }
    internal static Rect Slot(Rect frame,Rect button,double scale,IEnumerable<Rect> obstacles){
        // Reserve space even if the context meter is missing from the accessibility tree.
        var y=button.Top+button.Height/2;
        for(double x=button.Left-(20+ContextGap)*scale;x>=Math.Max(frame.Left+18*scale,button.Left-155*scale);x-=6*scale){
            var candidate=Clamp(frame,new Point(x,y),scale);
            if(!obstacles.Any(other=>other.IntersectsWith(candidate)))return candidate;
        }
        return Rect.Empty;
    }
}
