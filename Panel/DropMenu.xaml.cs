using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ChatStickers;

internal partial class DropMenu:ContextMenu {
    readonly bool right;
    internal DropMenu(Button target,bool alignRight=false){
        InitializeComponent();
        PlacementTarget=target;right=alignRight;
        Width=alignRight?196:204;
    }
    internal void ShowBelow(){
        HorizontalOffset=right?PlacementTarget.RenderSize.Width-Width+10:-10;
        IsOpen=true;
    }
    internal MenuItem Option(string label,string icon,RoutedEventHandler action){
        var item=new MenuItem{Header=label,Tag=Geometry.Parse(icon)};
        item.Click+=action;
        Items.Add(item);
        return item;
    }
}
