using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ChatStickers;

// A fixed five-column viewport. Scroll offsets are DIPs, as in the non-virtualized panel.
public sealed class ThumbnailPanel:VirtualizingPanel,IScrollInfo {
    internal const int Columns=5;
    internal const double Cell=94;
    readonly TranslateTransform translate=new();
    public ThumbnailPanel(){RenderTransform=translate;}
    int FirstRow(double offset)=>(int)(offset/ItemHeight)/3*3;
    public static readonly DependencyProperty ItemHeightProperty=DependencyProperty.Register(
        nameof(ItemHeight),typeof(double),typeof(ThumbnailPanel),new FrameworkPropertyMetadata(84d,FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double ItemHeight {get=>(double)GetValue(ItemHeightProperty);set=>SetValue(ItemHeightProperty,value);}
    public ScrollViewer? ScrollOwner {get;set;}
    public bool CanHorizontallyScroll {get;set;}
    public bool CanVerticallyScroll {get;set;}
    public double ExtentHeight {get;private set;}
    public double ExtentWidth=>Columns*Cell;
    public double ViewportHeight {get;private set;}
    public double ViewportWidth {get;private set;}
    public double VerticalOffset {get;private set;}
    public double HorizontalOffset=>0;
    public void LineUp()=>SetVerticalOffset(VerticalOffset-ItemHeight);
    public void LineDown()=>SetVerticalOffset(VerticalOffset+ItemHeight);
    public void MouseWheelUp()=>LineUp();
    public void MouseWheelDown()=>LineDown();
    public void PageUp()=>SetVerticalOffset(VerticalOffset-ViewportHeight);
    public void PageDown()=>SetVerticalOffset(VerticalOffset+ViewportHeight);
    public void LineLeft(){}
    public void LineRight(){}
    public void PageLeft(){}
    public void PageRight(){}
    public void MouseWheelLeft(){}
    public void MouseWheelRight(){}
    public void SetHorizontalOffset(double offset){}
    public void SetVerticalOffset(double offset){
        var next=Math.Clamp(offset,0,Math.Max(0,ExtentHeight-ViewportHeight));
        if(VerticalOffset==next)return;
        bool samePage=FirstRow(VerticalOffset)==FirstRow(next);
        VerticalOffset=next;
        ScrollOwner?.InvalidateScrollInfo();
        translate.Y=-VerticalOffset;
        if(!samePage)InvalidateMeasure();
    }
    void Reveal(double top,double bottom){
        if(top<VerticalOffset)SetVerticalOffset(top);
        else if(bottom>VerticalOffset+ViewportHeight)SetVerticalOffset(bottom-ViewportHeight);
    }
    protected override void BringIndexIntoView(int index){
        var top=index/Columns*ItemHeight;
        Reveal(top,top+ItemHeight);
        UpdateLayout();
    }
    public Rect MakeVisible(Visual visual,Rect rect){
        if(visual==this || !IsAncestorOf(visual)||rect.IsEmpty)return Rect.Empty;
        var bounds=visual.TransformToAncestor(this).TransformBounds(rect);
        Reveal(bounds.Top,bounds.Bottom);
        bounds.Offset(0,-VerticalOffset);
        bounds.Intersect(new Rect(0,0,ViewportWidth,ViewportHeight));return bounds;
    }
    protected override Size MeasureOverride(Size available){
        var owner=ItemsControl.GetItemsOwner(this);
        int count=owner?.Items.Count??0;
        double extent=((count+Columns-1)/Columns)*ItemHeight;
        double height=double.IsInfinity(available.Height)?extent:available.Height;
        double width=double.IsInfinity(available.Width)?ExtentWidth:available.Width;
        if(ViewportHeight!=height||ExtentHeight!=extent||ViewportWidth!=width){
            ViewportHeight=height;ViewportWidth=width;ExtentHeight=extent;
            VerticalOffset=Math.Clamp(VerticalOffset,0,Math.Max(0,extent-height));
            translate.Y=-VerticalOffset;
            ScrollOwner?.InvalidateScrollInfo();
        }
        // Reuse a strip for three rows of movement, including fractional and reverse scrolls.
        int start=FirstRow(VerticalOffset)*Columns;
        int end=Math.Min(count,start+((int)Math.Ceiling(height/ItemHeight)+3)*Columns);
        var children=InternalChildren;
        var gen=ItemContainerGenerator;
        for(int i=children.Count-1;i>=0;i--){
            var pos=new GeneratorPosition(i,0);
            int index=gen.IndexFromGeneratorPosition(pos);
            if(index>=start && index<end)continue;
            if(gen is IRecyclingItemContainerGenerator recycle)recycle.Recycle(pos,1);
            else gen.Remove(pos,1);
            RemoveInternalChildRange(i,1);
        }
        if(end>start){
            var startPos=gen.GeneratorPositionFromIndex(start);
            using(gen.StartAt(startPos,GeneratorDirection.Forward,true)){
                for(int i=start;i<end;i++){
                    var child=(UIElement)gen.GenerateNext(out bool fresh);
                    int local=i-start;
                    if(fresh || local>=children.Count || children[local]!=child){
                        if(local==children.Count)AddInternalChild(child);else InsertInternalChild(local,child);
                        gen.PrepareItemContainer(child);
                    }
                    child.Measure(new Size(Cell,ItemHeight));
                }
            }
        }
        return new Size(Math.Min(ExtentWidth,width),Math.Min(extent,height));
    }
    protected override Size ArrangeOverride(Size size){
        var children=InternalChildren;
        int first=children.Count==0?0:ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(0,0));
        for(int i=0;i<children.Count;i++){
            int index=i+first;
            children[i].Arrange(new Rect(index%Columns*Cell,index/Columns*ItemHeight,Cell,ItemHeight));
        }
        return size;
    }
    protected override void OnItemsChanged(object sender,ItemsChangedEventArgs args){
        base.OnItemsChanged(sender,args);
        // The picker replaces the read-only ItemsSource when a filter changes.
        if(args.Action==System.Collections.Specialized.NotifyCollectionChangedAction.Reset){
            if(InternalChildren.Count>0)RemoveInternalChildRange(0,InternalChildren.Count);
            VerticalOffset=0;translate.Y=0;
        }
        InvalidateMeasure();
    }
}
