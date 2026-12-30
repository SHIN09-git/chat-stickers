using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ChatStickers;

// Both the import sheet and the recycling picker use equally sized tiles. Keep the
// gesture in content coordinates and select by data item, never by recycled container.
internal sealed class Marquee {
    readonly Grid surface;
    readonly ListBox list;
    readonly Border outline;
    readonly Func<bool> enabled;
    readonly Action stopPreview;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(25)};
    sealed class Drag(ScrollViewer scroll, Panel panel, Rect viewport, Point start,Point anchor,
                      bool toggle,int columns,double width,double height,object? clicked){
        public readonly ScrollViewer Scroll=scroll;
        public readonly Panel Panel=panel;
        public readonly Rect View=viewport;
        public readonly Point Start=start, Anchor=anchor;
        public readonly bool Toggle=toggle;
        public readonly int Columns=columns;
        public readonly double Width=width, Height=height;
        public readonly object? Clicked=clicked;
        public Point Pointer=start;
        public HashSet<object>? Before;
        public HashSet<object> Hits=new();
    }
    Drag? drag;
    internal bool Active=>drag!=null;
    internal Marquee(Grid surface,ListBox list,Border outline,Func<bool> enabled,Action stopPreview){
        this.surface=surface;this.list=list;this.outline=outline;
        this.enabled=enabled;this.stopPreview=stopPreview;
        surface.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(Begin(e.GetPosition(surface),Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))e.Handled=true;
        };
        surface.PreviewMouseMove+=(_,e)=>{
            if(!Active)return;
            e.Handled=true;
            if(e.LeftButton==MouseButtonState.Pressed)Move(e.GetPosition(surface));
        };
        surface.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(!Active)return;
            e.Handled=true;Move(e.GetPosition(surface));Finish();
        };
        surface.LostMouseCapture+=(_,e)=>{if(e.OriginalSource==surface)Finish(true);};
        surface.PreviewMouseWheel+=(_,e)=>{
            if(drag is not { } d)return;
            e.Handled=true;
            if(d.Before!=null)d.Scroll.ScrollToVerticalOffset(d.Scroll.VerticalOffset-e.Delta*d.Height/120.0);
        };
        surface.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,e)=>{
            if(drag?.Scroll==e.OriginalSource)Draw();
        }));
        timer.Tick+=(_,_)=>ScrollEdge();
    }
    static T? Child<T>(DependencyObject node) where T:DependencyObject {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
            var part=VisualTreeHelper.GetChild(node,i);
            if(part is T match)return match;
            if(Child<T>(part) is T nested)return nested;
        }
        return null;
    }
    internal bool Begin(Point start,bool toggle=false){
        if(!enabled() || drag!=null || list.Items.Count==0)return false;
        if(Child<ScrollViewer>(list) is not { } scroll ||
           Child<ScrollContentPresenter>(scroll) is not { } presenter)return false;
        var view=new Rect(presenter.TranslatePoint(new Point(),surface),presenter.RenderSize);
        if(start.X>=view.Right||start.Y<view.Top||start.Y>=view.Bottom)return false;
        Panel panel;int columns;double w,h;
        if(Child<ThumbnailPanel>(list) is { } virtualGrid){
            panel=virtualGrid;columns=ThumbnailPanel.Columns;w=ThumbnailPanel.Cell;h=virtualGrid.ItemHeight;
        }else if(Child<WrapPanel>(list) is { } wrap){
            panel=wrap;w=wrap.ItemWidth;h=wrap.ItemHeight;
            columns=Math.Max(1,(int)Math.Floor((wrap.ActualWidth+.01)/w));
        }else return false;
        stopPreview();
        var hit=surface.InputHitTest(start) as DependencyObject;
        var item=hit==null?null:ItemsControl.ContainerFromElement(list,hit) as ListBoxItem;
        drag=new Drag(scroll,panel,view,start,surface.TranslatePoint(start,panel),toggle,columns,w,h,item?.DataContext);
        if(surface.CaptureMouse())return true;
        Finish(true);return false;
    }
    internal void Move(Point pointer){
        if(drag is not { } d)return;
        d.Pointer=pointer;
        if(d.Before==null){
            var delta=pointer-d.Start;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
               Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            d.Before=list.SelectedItems.Cast<object>().ToHashSet();
            outline.Visibility=Visibility.Visible;
            surface.Cursor=Cursors.Cross;
            timer.Start();
        }
        Draw();
    }
    void Draw(){
        if(drag is not {Before:not null} d)return;
        var view=d.View;
        var p=new Point(Math.Clamp(d.Pointer.X,0,view.Right),Math.Clamp(d.Pointer.Y,view.Top,view.Bottom));
        var area=new Rect(d.Anchor,surface.TranslatePoint(p,d.Panel));
        var visible=new Rect(d.Panel.TranslatePoint(d.Anchor,surface),p);
        visible.Intersect(new Rect(0,view.Top,view.Right,view.Height));
        if(!visible.IsEmpty){
            Canvas.SetLeft(outline,visible.Left);Canvas.SetTop(outline,visible.Top);
            outline.Width=Math.Max(1,visible.Width);outline.Height=Math.Max(1,visible.Height);
        }
        var hits=new HashSet<object>();
        int first=Math.Max(0,(int)Math.Floor(area.Top/d.Height)*d.Columns);
        int last=Math.Min(list.Items.Count,((int)Math.Floor(area.Bottom/d.Height)+1)*d.Columns);
        for(int i=first;i<last;i++){
            var rect=new Rect(i%d.Columns*d.Width+3,i/d.Columns*d.Height+3,d.Width-6,d.Height-6);
            if(area.IntersectsWith(rect))hits.Add(list.Items[i]);
        }
        foreach(var item in d.Hits)if(!hits.Contains(item))Set(item,d.Before.Contains(item));
        foreach(var item in hits)if(!d.Hits.Contains(item))Set(item,!d.Toggle||!d.Before.Contains(item));
        d.Hits=hits;
    }
    void Set(object item,bool selected){
        if(list.SelectedItems.Contains(item)==selected)return;
        if(selected)list.SelectedItems.Add(item);else list.SelectedItems.Remove(item);
    }
    void ScrollEdge(){
        if(drag is not {Before:not null} d)return;
        double y=d.Pointer.Y,top=d.View.Top+24,bottom=d.View.Bottom-24;
        var distance=y<top?y-top:y>bottom?y-bottom:0;
        if(distance==0)return;
        d.Scroll.ScrollToVerticalOffset(d.Scroll.VerticalOffset+Math.Sign(distance)*Math.Clamp(Math.Abs(distance)*.55,3,21));
    }
    internal void Finish(bool cancel=false){
        if(drag is not { } d)return;
        drag=null;timer.Stop();
        surface.ClearValue(FrameworkElement.CursorProperty);
        outline.Visibility=Visibility.Collapsed;
        if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();
        if(cancel && d.Before!=null){
            foreach(var item in d.Hits)Set(item,d.Before.Contains(item));
        }else if(!cancel && d.Before==null && d.Clicked is { } clicked){
            Set(clicked,!list.SelectedItems.Contains(clicked));
        }
    }
}
