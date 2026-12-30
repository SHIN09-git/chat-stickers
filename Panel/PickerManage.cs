using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ChatStickers;

public partial class Picker {
    internal readonly Marquee managementSelection;
    internal bool Managing {get;private set;}
    bool removing;
    Card[]? confirmation;
    bool Confirming=>confirmation!=null;

    internal DropMenu CreateMoreMenu(){
        var menu=new DropMenu(MoreButton,true){Width=274};
        void Switch(string title,string path,bool initial,Action<bool> changed){
            var option=menu.Option(title,path,(sender,_)=>changed(((MenuItem)sender).IsChecked));
            option.IsCheckable=true;
            option.IsChecked=initial;
        }
        menu.Option("管理表情","M2 2 H7 V7 H2 Z M11 2 H16 V7 H11 Z M2 11 H7 V16 H2 Z M10.5 13.5 L12.5 15.5 L16.5 10.5",
            (_,_)=>BeginManagement()).IsEnabled=!importing;
        menu.Option("打开图库文件夹","M1.5 6 V4 Q1.5 3 3 3 H7 L9 5 H15 Q16.5 5 16.5 6.5 V14 Q16.5 15.5 15 15.5 H3 Q1.5 15.5 1.5 14 Z M2 8 H16",(_,_)=>Folder());
        menu.Option("自定义图库文件夹…","M2 13 V4 H7 L9 6 H16 V10 M8 15 L14 9 L16 11 L10 17 H8 Z",
            (_,_)=>ChooseHome(false)).IsEnabled=!importing&&!recognition.Active;
        if(location.Custom)menu.Option("恢复默认图库","M2 9 L9 2 L16 9 M4 8 V16 H14 V8",
            (_,_)=>ChooseHome(true)).IsEnabled=!importing&&!recognition.Active;
        if(library.AllowReplies){
            int missing=MissingLabels;
            menu.Option($"补打标签（{missing}）","M2 6 V2 H6 M12 2 H16 V6 M16 12 V16 H12 M6 16 H2 V12 M5 9 H13",FillTags)
                .IsEnabled=missing>0&&!recognition.Active&&!importing;
        }
        menu.Items.Add(new Separator());
        Switch("自动粘贴到 Codex","M6 3 H4 Q2 3 2 5 V14 Q2 16 4 16 H13 Q15 16 15 14 V5 Q15 3 13 3 H11 M6 1.5 H11 V5 H6 Z M6 9 H11 M6 12 H10",
            library.Paste,value=>{library.Paste=value;SavePrefs();});
        Switch("在 Codex 显示表情按钮","M16.5 9 A7.5 7.5 0 1 1 1.5 9 A7.5 7.5 0 1 1 16.5 9 M6.5 7 V7.6 M11.5 7 V7.6 M6 11 Q9 14.5 12 11",
            Launcher.Enabled,Launcher.Toggle);
        menu.Option("恢复按钮位置","M2 2 V7 H7 M2.5 7 A7 7 0 1 1 4 14",(_,_)=>Launcher.ResetAnchor());
        menu.Items.Add(new Separator());
        menu.Option("退出","M8 2 H4 Q2 2 2 4 V14 Q2 16 4 16 H8 M7 9 H16 M12 5 L16 9 L12 13",(_,_)=>Quit());
        return menu;
    }
    bool switching;
    async void ChooseHome(bool restore){
        if(importing||recognition.Active||busy||inDialog||quitting)return;
        inDialog=true;
        try{
            var target=location.Default;
            if(!restore){
                var dialog=new Microsoft.Win32.OpenFolderDialog{Title="选择图库存放位置",Multiselect=false};
                if(dialog.ShowDialog(this)!=true)return;
                try{target=location.Destination(dialog.FolderName,library.Home);}
                catch(Exception){Status.Text="请另选位置，避免嵌套或覆盖同名文件夹";return;}
            }
            bool copy=!restore&&!Directory.Exists(target);
            string note=copy?"将复制表情、标签、顺序和设置。保留原件，以后两边独立保存。":"使用该图库原有的表情和设置，不合并或删除当前图库。";
            if(MessageBox.Show(this,target+"\n\n"+note,copy?"复制图库并切换？":"切换到已有图库？",
                MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            await SwitchHome(target,copy);
        }catch(Exception){Status.Text="未切换，请检查磁盘空间和文件夹权限";}
        finally{inDialog=false;}
    }
    internal async Task SwitchHome(string target,bool copy){
        StopPreview();
        switching=busy=true;
        PanelBody.IsEnabled=false;
        Status.Text=copy?"正在复制图库…":"正在切换图库…";
        try{
            var next=await Task.Run(()=>location.Change(library,target,copy));
            recognition.Updated-=TagProgress;
            library=next;
            recognition=new Recognition(library);
            recognition.Updated+=TagProgress;
            AutoTags.IsChecked=library.AllowReplies;
            importSummary="已切换图库，原件已保留";
            Search.Clear();SelectTab("全部");Refresh();Hint();
        }finally{
            PanelBody.IsEnabled=true;
            switching=busy=false;
        }
    }
    internal void BeginManagement(){
        if(Managing||Arranging||busy||inDialog||importing)return;
        StopPreview();
        dragCard=null;origin=null;
        Cards.UnselectAll();
        Cards.SelectionMode=SelectionMode.Multiple;
        Managing=true;
        LibraryTitle.Text="管理表情";
        Actions.Visibility=SortButton.Visibility=Visibility.Collapsed;
        ManageActions.Visibility=ManageBar.Visibility=Visibility.Visible;
        UpdateManagement();
        Cards.Focus();
    }
    void EndManagementClick(object sender,RoutedEventArgs e)=>EndManagement();
    void EndManagement(){
        if(!Managing||removing)return;
        managementSelection.Finish(true);
        CloseConfirmation();
        Managing=false;
        Cards.UnselectAll();
        Cards.SelectionMode=SelectionMode.Single;
        LibraryTitle.Text="表情库";
        ManageActions.Visibility=ManageBar.Visibility=Visibility.Collapsed;
        Actions.Visibility=Visibility.Visible;
        Refresh();Hint();
        if(IsVisible)Search.Focus();
    }
    void UpdateManagement(string? message=null){
        int n=Cards.SelectedItems.Count,total=Cards.Items.Count;
        ManageAll.IsEnabled=total>0;
        ManageAll.IsChecked=n>0&&n==total;
        ManageCount.Text=message??$"已选 {n} 张";
        RemoveSelected.IsEnabled=n>0&&!Confirming;
        RestorePack.Visibility=library.HiddenCount>0?Visibility.Visible:Visibility.Collapsed;
    }
    void ToggleManaged(object sender,RoutedEventArgs e){
        if(!Managing||Confirming)return;
        if(ManageAll.IsChecked==true)Cards.SelectAll();else Cards.UnselectAll();
    }
    void ManagementKey(KeyEventArgs e){
        if(removing){e.Handled=true;return;}
        if(e.Key==Key.Escape){
            if(managementSelection.Active)managementSelection.Finish(true);
            else if(Confirming)CloseConfirmation();
            else EndManagement();
            e.Handled=true;
        }else if(managementSelection.Active)e.Handled=true;
        else if(!Confirming && !Search.IsKeyboardFocusWithin && e.Key==Key.A && Keyboard.Modifiers==ModifierKeys.Control){
            Cards.SelectAll();e.Handled=true;
        }
    }
    void RequestRemoval(object sender,RoutedEventArgs e){
        if(!Managing||Confirming||Cards.SelectedItems.Count==0||managementSelection.Active)return;
        StopPreview();
        confirmation=Cards.SelectedItems.Cast<Card>().ToArray();
        int personal=confirmation.Count(c=>c.Group=="我的"),builtins=confirmation.Length-personal;
        ConfirmHeading.Text=$"删除选中的 {confirmation.Length} 张表情？";
        ConfirmNote.Text=personal==0?"内置表情可在管理页恢复。":
            builtins==0?"仅删除库内副本和标签，原文件不受影响。":
            $"{personal} 张收藏只删库内副本和标签，保留原图。\n{builtins} 张内置表情可在管理页恢复。";
        PanelBody.IsEnabled=false;
        ConfirmLayer.Visibility=Visibility.Visible;
        CancelRemoval.Focus();
    }
    void CloseConfirmation(){
        if(!Confirming||removing)return;
        confirmation=null;
        ConfirmLayer.Visibility=Visibility.Collapsed;
        PanelBody.IsEnabled=CancelRemoval.IsEnabled=ConfirmRemoval.IsEnabled=true;
        ConfirmRemoval.Content="确认删除";
        UpdateManagement();
    }
    void CancelRemovalClick(object sender,RoutedEventArgs e)=>CloseConfirmation();
    async void ConfirmRemovalClick(object sender,RoutedEventArgs e)=>await DeleteConfirmed();
    internal async Task DeleteConfirmed(Action<string>? recycle=null){
        if(!Managing||removing||confirmation is not {Length:>0} chosen)return;
        busy=removing=true;
        CancelRemoval.IsEnabled=ConfirmRemoval.IsEnabled=false;
        ConfirmRemoval.Content="删除中…";
        Library.Removal? result=null;
        try{
            result=await library.RemoveAsync(chosen,recognition,recycle);
            if(result.Removed.Count>0)importSummary="";
        }catch(Exception){
            try{library.Refresh();}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        }finally{
            busy=removing=false;
            CloseConfirmation();
        }
        Refresh();Hint();
        if(result==null){UpdateManagement("未能完成删除，请检查图库");return;}
        if(result.Failed!=0){
            var missed=chosen.Where(c=>!result.Removed.Contains(c.Id)).Select(c=>c.Id).ToHashSet();
            foreach(Card c in Cards.Items)if(missed.Contains(c.Id))Cards.SelectedItems.Add(c);
        }
        var status=result.Failed>0?$"已删除 {result.Removed.Count} 张，{result.Failed} 张未删除":
            result.MetadataError?"已移除，部分记录未清理":$"已删除 {result.Removed.Count} 张";
        UpdateManagement(status);
    }
    void RestoreDefaults(object sender,RoutedEventArgs e){
        if(!Managing||Confirming||library.HiddenCount==0)return;
        try{
            int count=library.HiddenCount;
            library.RestoreBuiltins();
            Search.Clear();SelectTab("全部");Refresh();UpdateManagement($"已恢复 {count} 张内置表情");
        }catch(Exception){UpdateManagement("恢复失败，请重试");}
    }
}
