using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ChatStickers;

public partial class Picker {
    List<Card>? draft;
    bool Arranging=>draft!=null;
    int sourceIndex=-1,insertAt;
    Point pressAt;
    readonly DispatcherTimer scrollOrder=new(){Interval=TimeSpan.FromMilliseconds(115)};

    internal DropMenu CreateSortMenu(){
        var menu=new DropMenu(SortButton,true);
        void Mode(string title,StickerOrder order){
            var item=new MenuItem{Header=title,Tag=Geometry.Empty,IsChecked=library.Order==order};
            item.Click+=(_,_)=>{
                try{library.SelectOrder(order);Refresh();Hint();}
                catch(Exception){Status.Text="无法保存排序";}
            };
            menu.Items.Add(item);
        }
        Mode("最新添加在前",StickerOrder.Newest);
        Mode("最早添加在前",StickerOrder.Oldest);
        if(library.HasManual)Mode("自定义顺序",StickerOrder.Manual);
        if(library.Filter(category,"").Take(2).Count()==2){
            menu.Items.Add(new Separator());
            menu.Option("拖动调整顺序","M2 4 H16 M2 9 H16 M2 14 H16",(_,_)=>BeginArrangement());
        }
        return menu;
    }
    void OpenSort(object sender,RoutedEventArgs e){
        if(!busy&&!Managing&&!Arranging&&!importing&&category!="最近")CreateSortMenu().ShowBelow();
    }
    internal void BeginArrangement(){
        if(busy||Managing||Arranging||importing||category=="最近")return;
        StopPreview();
        origin=null;dragCard=null;
        draft=library.Filter(category,"").ToList();
        Actions.Visibility=SortButton.Visibility=SearchBar.Visibility=Visibility.Collapsed;
        Categories.IsEnabled=false;
        ArrangeBar.Visibility=Visibility.Visible;
        Empty.Visibility=Visibility.Collapsed;
        Count.Text=draft.Count+" 张";
        Cards.ItemsSource=draft;
        Cards.SelectedIndex=-1;
        Cards.Focus();
        scrollOrder.Tick+=ScrollOrder;
    }
    void CancelArrangement(object sender,RoutedEventArgs e)=>EndArrangement();
    void SaveArrangement(object sender,RoutedEventArgs e){
        if(draft==null)return;
        try{library.ApplyArrangement(category,draft);}
        catch(Exception){Status.Text="无法保存排序，请重试";return;}
        EndArrangement();
    }
    void EndArrangement(){
        if(!Arranging)return;
        StopReorderDrag();
        scrollOrder.Tick-=ScrollOrder;
        draft=null;
        Actions.Visibility=SearchBar.Visibility=Visibility.Visible;
        Categories.IsEnabled=true;
        ArrangeBar.Visibility=Visibility.Collapsed;
        Refresh();Hint();
        if(IsVisible)Search.Focus();
    }
    // Only the dedicated edit mode captures the mouse. Normal animated file drag is unchanged.
    void ArrangeDown(object sender,MouseButtonEventArgs e){
        if(draft==null || ItemsControl.ContainerFromElement(Cards,e.OriginalSource as DependencyObject)
                is not ListBoxItem { DataContext:Card card })return;
        e.Handled=true;
        if(!Cards.CaptureMouse())return;
        sourceIndex=draft.IndexOf(card);
        pressAt=e.GetPosition(CardArea);
        Cards.SelectedIndex=sourceIndex;
    }
    void ArrangeMove(object sender,MouseEventArgs e){
        if(sourceIndex<0||draft==null)return;
        e.Handled=true;
        if(e.LeftButton!=MouseButtonState.Pressed){StopReorderDrag();return;}
        Point pos=e.GetPosition(CardArea);
        if(!scrollOrder.IsEnabled){
            if((pos-pressAt).Length<5)return;
            DragPreview.Source=draft[sourceIndex].Image;
            DragPreview.Visibility=InsertMark.Visibility=Visibility.Visible;
            scrollOrder.Start();
        }
        PreviewSlot(pos);
    }
    void ScrollOrder(object? sender,EventArgs e){
        if(!Cards.IsMouseCaptured||Mouse.LeftButton!=MouseButtonState.Pressed){StopReorderDrag();return;}
        var point=Mouse.GetPosition(CardArea);
        if(Child<ThumbnailPanel>(Cards) is not { } panel)return;
        if(point.Y<22)panel.LineUp();
        else if(point.Y>CardArea.ActualHeight-22)panel.LineDown();
        PreviewSlot(point);
    }
    internal int PreviewSlot(Point point){
        if(draft==null||draft.Count==0||Child<ThumbnailPanel>(Cards) is not { } panel)return -1;
        const int cols=ThumbnailPanel.Columns;
        const double width=ThumbnailPanel.Cell;
        // TranslatePoint includes the scrolling transform, including fractional row offsets.
        Point start=panel.TranslatePoint(new Point(),CardArea);
        double height=panel.ItemHeight;
        int row=Math.Max(0,(int)Math.Floor((point.Y-start.Y)/height));
        int col=Math.Clamp((int)Math.Floor((point.X-start.X)/width+.5),0,cols);
        insertAt=Math.Min(row*cols+col,draft.Count);
        if(row*cols+col>draft.Count){
            row=(draft.Count-1)/cols;
            col=draft.Count-row*cols;
        }
        Canvas.SetLeft(InsertMark,start.X+col*width-1.5);
        Canvas.SetTop(InsertMark,start.Y+row*height+6);InsertMark.Height=height-12;
        Canvas.SetLeft(DragPreview,point.X-33);Canvas.SetTop(DragPreview,point.Y-33);
        return insertAt;
    }
    void ArrangeUp(MouseButtonEventArgs e){
        if(sourceIndex<0)return;
        e.Handled=true;
        var point=e.GetPosition(CardArea);
        if(scrollOrder.IsEnabled&&new Rect(CardArea.RenderSize).Contains(point)){
            PreviewSlot(point);
            MoveInDraft(sourceIndex,insertAt);
        }
        StopReorderDrag();
    }
    internal void MoveInDraft(int from,int slot){
        if(draft==null || from<0||from>=draft.Count || slot<0||slot>draft.Count)return;
        int to=slot>from?slot-1:slot;
        if(from==to)return;
        var card=draft[from];
        var offset=Child<ScrollViewer>(Cards)?.VerticalOffset??0;
        draft.RemoveAt(from);draft.Insert(to,card);
        Cards.Items.Refresh();
        Cards.SelectedIndex=to;
        Cards.UpdateLayout();
        Child<ScrollViewer>(Cards)?.ScrollToVerticalOffset(offset);
    }
    void ArrangeLost(object sender,MouseEventArgs e){
        if(sourceIndex>=0 && !Cards.IsMouseCaptured)StopReorderDrag();
    }
    void StopReorderDrag(){
        sourceIndex=-1;
        scrollOrder.Stop();
        DragPreview.Source=null;
        DragPreview.Visibility=InsertMark.Visibility=Visibility.Collapsed;
        if(Cards.IsMouseCaptured)Cards.ReleaseMouseCapture();
        if(Arranging)Cards.SelectedIndex=-1;
    }
}
