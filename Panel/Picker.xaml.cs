using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Threading;
using WF=System.Windows.Forms;

namespace ChatStickers;

public partial class Picker:Window {
    Library library;
    readonly LibraryLocation location;
    internal Recognition recognition;
    bool importing;
    string importSummary="";
    readonly WF.NotifyIcon tray;
    readonly IntPtr handle;
    IntPtr previous,pasteTarget;
    bool pastable;
    bool busy;
    bool inDialog;
    string category="全部";
    internal readonly Smile Launcher;
    internal readonly DropMenu ImportOptions;
    internal bool LaunchEnabled=>Launcher.Enabled;
    internal Picker(Library library,Recognition? queue=null,LibraryLocation? location=null){
        this.location=location??new LibraryLocation(library.Home);
        this.library=library;
        InitializeComponent();
        ImportOptions=CreateImportMenu();
        managementSelection=new Marquee(CardArea,Cards,ManagementBox,()=>Managing&&!Confirming&&!busy,StopPreview);
        Cards.SelectionChanged+=(_,_)=>{if(Managing)UpdateManagement();};
        Cards.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((_,e)=>{
            if(e.VerticalChange!=0 && preview!=null &&
                Cards.ItemContainerGenerator.ContainerFromItem(preview) is not ListBoxItem {IsMouseOver:true})
                StopPreview();
        }));
        IsVisibleChanged+=(_,_)=>{if(!IsVisible){CloseConsent();StopPreview();EndArrangement();EndManagement();}};
        AutoTags.IsChecked=library.AllowReplies;
        recognition=queue??new Recognition(library);
        recognition.Updated+=TagProgress;
#if DEBUG
        ShowInTaskbar=true;
#endif
        handle=new WindowInteropHelper(this).EnsureHandle();
        Desktop.RoundCorners(handle);
        Launcher=new Smile(this,this.location.Default);
        Deactivated+=(_,_)=>{
            managementSelection.Finish(true);
            if(pastable && IsVisible && !inDialog && !dragging && !busy && !quitting)
                Dispatcher.BeginInvoke(new Action(()=>{if(!IsActive && IsVisible && !inDialog && !busy && !quitting)Hide();}));
        };
        var ico=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!;
        var menu=new WF.ContextMenuStrip();
        menu.Items.Add("打开表情库",null,(_,_)=>Open(false));
        menu.Items.Add("从 QQ 导入",null,(_,_)=>TrayImport(ImportFrom.QQ));
        menu.Items.Add("从剪贴板导入",null,(_,_)=>TrayImport(ImportFrom.Clipboard));
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("打开图库文件夹",null,(_,_)=>Folder());
        menu.Items.Add("退出",null,(_,_)=>Quit());
        tray=new WF.NotifyIcon{Icon=ico,Text="表情库",Visible=true,ContextMenuStrip=menu};
        tray.MouseClick+=(_,e)=>{if(e.Button==WF.MouseButtons.Left)Open(false);};
        Application.Current.Exit+=(_,_)=>{this.recognition.Stop();Launcher.Stop();tray.Dispose();ico.Dispose();};
        var groups=library.Builtins.Count==0 ? new[]{"全部","最近"} : new[]{"全部","斗图","心情","日常","我的","最近"};
        foreach(var g in groups){
            var button=new RadioButton{Content=g,GroupName="group"};
            button.Checked+=(_,_)=>{category=g;Refresh();Hint();};
            Categories.Children.Add(button);
        }
        SelectTab("全部");
        recognition.Start();
        Closing+=(_,e)=>{if(!quitting){e.Cancel=true;if(!removing)Dismiss();}};
    }
    bool quitting;
    async void Quit(){
        if(quitting||removing||switching)return;
        quitting=true;
        Hide();
        recognition.Stop();
        await recognition.Completion;
        Application.Current.Shutdown();
    }
    internal void Folder(Action<ProcessStartInfo>? launch=null){
        string? resolved=null;
        try{
            var command=Desktop.FolderCommand(library.UserFiles);
            resolved=command.ArgumentList[0];
            if(launch!=null)launch(command);
            else{
                using var explorer=Process.Start(command);
                if(explorer==null)throw new InvalidOperationException();
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                                  or InvalidOperationException or NotSupportedException or ArgumentException or System.Security.SecurityException){
            var reason=File.Exists(library.UserFiles)?"图库路径被同名文件占用，请检查该文件":
                e is UnauthorizedAccessException or System.ComponentModel.Win32Exception {NativeErrorCode:5}?"无法访问图库文件夹，请检查权限":
                resolved!=null?"请按 Win + R 打开 "+resolved:"无法定位图库文件夹，请检查路径和访问权限";
            if(IsVisible){
                Status.Text=reason;
                Dot.Fill=Brushes.DarkOrange;
            }else tray.ShowBalloonTip(4000,"表情库",reason,WF.ToolTipIcon.Warning);
        }
    }
#if DEBUG
    internal bool Bench;
#endif
    internal void Open(bool fromButton, Rect? anchor=null){
        if(busy||inDialog||Arranging||Managing||AskingConsent)return;
        previous=Desktop.GetForegroundWindow();
        importSummary="";
        pastable=fromButton && Desktop.IsCodex(previous);
        pasteTarget=pastable?previous:Desktop.PasteTarget(previous);
        library.RefreshIfChanged();
        Search.Text="";
        if(category=="最近" && library.Recent.Count==0) SelectTab("全部");
        Refresh();Hint();
#if DEBUG
        if(Bench){Show();UpdateLayout();return;}
#endif
        Rect popup=Rect.Empty;
        if(anchor is Rect a){
            popup=Anchor.PopupRect(a,Anchor.Area(a.TopLeft),Anchor.Scale(previous));
            Anchor.Place(handle,popup);
        }else Desktop.Center(this);
        Show();if(!popup.IsEmpty)Anchor.Place(handle,popup);
        Activate();Desktop.SetForegroundWindow(handle);
        Search.Focus();
    }
    void Dismiss(IntPtr returnTo=default){
        bool ours=Desktop.GetForegroundWindow()==handle;
        // Transfer focus while this window still owns foreground activation rights.
        var target=returnTo!=IntPtr.Zero?returnTo:previous;
        if(ours && target!=IntPtr.Zero && target!=handle)Desktop.SetForegroundWindow(target);
        Hide();
    }
    void StartDrag(object sender,MouseButtonEventArgs e){if(e.ButtonState==MouseButtonState.Pressed)DragMove();}
    void ClosePanel(object sender,RoutedEventArgs e)=>Dismiss();
    void ClearSearch(object sender,RoutedEventArgs e){Search.Clear();Search.Focus();}
    void SelectTab(string tab)=>Categories.Children.OfType<RadioButton>().First(x=>(string)x.Content==tab).IsChecked=true;
    int MissingLabels=>library.All.Count(c=>c.Group=="我的"&&c.Info==null);
    void Hint(){
        int missing=library.AllowReplies?MissingLabels:0;
        AutoTags.IsEnabled=library.AllowReplies||(!recognition.Active&&!importing);
        var active=recognition.Active;
        var error=recognition.Error;
        bool personal=category=="我的" || (library.Builtins.Count==0 && category=="全部");
        bool retry=missing>0 && !active && !importing && (personal||error.Length>0);
        Retry.Visibility=retry?Visibility.Visible:Visibility.Collapsed;
        Retry.Content=error.Length>0?"重试":"补打标签";
        Dot.Fill=new SolidColorBrush(Color.FromRgb(108,114,126));
        if(importing){Status.Text="导入中…";return;}
        if(library.FolderUnavailable){
            Status.Text="图库文件夹不可用，请检查路径和访问权限";
            Dot.Fill=Brushes.DarkOrange;
            return;
        }
        if(!library.AllowReplies){Status.Text=importSummary;return;}
        if(active){
            int finished=recognition.Done+recognition.Failed;
            Status.Text=$"Codex 识别中   {finished} / {finished+recognition.Remaining}";
            return;
        }
        if(error.Length>0&&missing>0){
            Status.Text=error+"  ·  "+missing+" 张未识别";
            Dot.Fill=Brushes.DarkOrange;
        }else if(missing>0 && personal){
            Status.Text=importSummary.Length>0?importSummary:$"{missing} 张未识别";
        }else Status.Text=importSummary;
    }
    void TagProgress(){
        if(!Managing && recognition.Changed && Search.Text.Trim().Length>0){
            Refresh();
        }
        if(library.AllowReplies && !recognition.Active && recognition.Done>0){
            importSummary=$"已识别 {recognition.Done} 张";
        }
        Hint();
    }
    void FillTags(object sender,RoutedEventArgs e){recognition.Fill();Hint();}
    bool AskingConsent=>ConsentLayer.Visibility==Visibility.Visible;
    void ChangeTagging(object sender,RoutedEventArgs e){
        AutoTags.IsChecked=library.AllowReplies;
        if(library.AllowReplies){SetReplies(false);return;}
        if(importing||recognition.Active||AskingConsent)return;
        StopPreview();
        int missing=MissingLabels;
        ConsentNote.Text=missing>0
            ?$"图库中有 {missing} 张表情还没有标签。\nCodex 会收到这些表情和新导入表情的缩略图，自动识别内容并打标签。"
            :"已有标签会直接使用。Codex 会收到新导入表情的缩略图，自动识别内容并打标签。";
        PanelBody.IsEnabled=false;
        ConsentLayer.Visibility=Visibility.Visible;
        CancelConsent.Focus();
    }
    void CloseConsent(){
        if(!AskingConsent)return;
        ConsentLayer.Visibility=Visibility.Collapsed;
        PanelBody.IsEnabled=true;
        if(IsVisible)AutoTags.Focus();
    }
    void CancelReplyClick(object sender,RoutedEventArgs e)=>CloseConsent();
    void EnableReplyClick(object sender,RoutedEventArgs e){
        if(!AskingConsent)return;
        CloseConsent();
        SetReplies(true);
    }
    void SetReplies(bool enabled){
        library.AllowReplies=enabled;
        importSummary="";
        if(!enabled)recognition.Disable();
        try{library.Save();}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            // Keep the switch in sync with the setting read by the chat picker.
            library.AllowReplies=!enabled;
            AutoTags.IsChecked=library.AllowReplies;
            importSummary=enabled?"设置保存失败，未开启":"关闭失败，请检查图库写入权限后重试";
            Hint();return;
        }
        AutoTags.IsChecked=enabled;
        if(enabled)recognition.Fill();
        Hint();
    }
    void More(object sender,RoutedEventArgs e){
        if(!busy&&!inDialog&&!Managing&&!Arranging)CreateMoreMenu().ShowBelow();
    }
    void QueryChanged(object sender,TextChangedEventArgs e){
        Placeholder.Visibility=Search.Text.Length>0?Visibility.Collapsed:Visibility.Visible;
        Clear.Visibility=Search.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        Refresh();
        Hint();
    }
    static T? Child<T>(DependencyObject root) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var sub=VisualTreeHelper.GetChild(root,i);
            if(sub is T ok)return ok;
            var match=Child<T>(sub);
            if(match!=null)return match;
        }
        return null;
    }
    void OnWheel(object sender,MouseWheelEventArgs e){
        if(Child<ScrollViewer>(Cards) is ScrollViewer scroll){
            var row=Child<ThumbnailPanel>(Cards)?.ItemHeight??84;
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta*row/120.0);
            e.Handled=true;
        }
    }
    void Refresh(){
        if(Arranging)return;
        if(Managing){managementSelection.Finish(true);Cards.UnselectAll();}
        SortButton.Visibility=Managing||category=="最近"||library.All.Count==0?Visibility.Collapsed:Visibility.Visible;
        SortButton.IsEnabled=!importing;
        StopPreview();
        var result=library.Filter(category,Search.Text);
        var filtered=result as List<Card>??result.ToList();
        if(!ReferenceEquals(Cards.ItemsSource,filtered) &&
           !(Cards.ItemsSource is List<Card> old && old.Count==filtered.Count &&
             old.SequenceEqual(filtered,ReferenceEqualityComparer.Instance)))Cards.ItemsSource=filtered;
        else Cards.SelectedIndex=-1;
        Count.Text=filtered.Count+" 张";
        if(Managing)UpdateManagement();
        Empty.Visibility=filtered.Count==0?Visibility.Visible:Visibility.Collapsed;
        EmptyNote.Text=Search.Text.Trim().Length>0?"没有搜索结果":
              category=="最近"?"暂无记录":library.All.Count==0&&!Managing?"拖入图片，或点右上角「导入」":"暂无表情";
        if(Child<ScrollViewer>(Cards) is {VerticalOffset:>0} viewer)viewer.ScrollToTop();
    }
    void KeyPress(object sender,KeyEventArgs e){
        if(AskingConsent){
            if(e.Key==Key.Escape){CloseConsent();e.Handled=true;}
            return;
        }
        if(Managing){ManagementKey(e);return;}
        if(Arranging){
            if(e.Key==Key.Escape){EndArrangement();e.Handled=true;}
            return;
        }
        if(e.Key==Key.Escape){Dismiss();e.Handled=true;}
        else if(e.Key==Key.Enter && (Search.IsKeyboardFocusWithin||Cards.IsKeyboardFocusWithin)){
            if(Cards.Items.Count>0)_=Send((Card)(Cards.SelectedItem??Cards.Items[0]),Keyboard.Modifiers!=ModifierKeys.None);
            e.Handled=true;
        }else if(Search.IsKeyboardFocusWithin && e.Key==Key.Down && Cards.Items.Count>0){
            Cards.SelectedIndex=0;
            ((ListBoxItem)Cards.ItemContainerGenerator.ContainerFromIndex(0))?.Focus();e.Handled=true;
        }else if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){
            Search.Focus();Search.SelectAll();e.Handled=true;
        }
    }

    CancellationTokenSource? play;
    Card? preview;
    Point? origin;
    Card? dragCard;
    bool dragging;
    void EnterCard(object sender,MouseEventArgs e){
        if(!Arranging && !managementSelection.Active && !Confirming && sender is ListBoxItem { DataContext:Card { Animated:true } card })_=Play(card);
    }
    void LeaveCard(object sender,MouseEventArgs e){
        if(sender is ListBoxItem item && ReferenceEquals(item.DataContext,preview))StopPreview();
    }
    void StopPreview(){
        play?.Cancel();play=null;
        preview?.ShowFrame(null);preview=null;
    }
    internal async Task Play(Card card){
        StopPreview();
        using var source=new CancellationTokenSource();
        play=source;preview=card;
        var token=source.Token;
        try{
            await Motion.Play(()=>new Motion(card.FileName),card.ShowFrame,token);
        }catch(OperationCanceledException){}
        catch(Exception){Status.Text="动图播放失败";}
        finally{if(ReferenceEquals(play,source))StopPreview();}
    }
    void BeginDragCard(object sender,MouseButtonEventArgs e){
        if(Arranging||Managing)return;
        dragCard=(sender as ListBoxItem)?.DataContext as Card;
        origin=dragCard?.Animated==true?e.GetPosition(this):null;
    }
    void MoveCard(object sender,MouseEventArgs e){
        if(Arranging || Managing || dragging || origin is not Point start || dragCard==null || e.LeftButton!=MouseButtonState.Pressed)return;
        var move=e.GetPosition(this)-start;
        if(Math.Abs(move.X)<SystemParameters.MinimumHorizontalDragDistance &&
           Math.Abs(move.Y)<SystemParameters.MinimumVerticalDragDistance)return;
        var card=dragCard;
        origin=null;dragCard=null;dragging=true;StopPreview();
        try{
            var data=Desktop.FilePayload(card.FileName);
            var effect=DragDrop.DoDragDrop((ListBoxItem)sender,data,DragDropEffects.Copy);
            if(effect==DragDropEffects.Copy){SavePrefs(card.Id);Hide();}
        }catch(Exception){Status.Text="拖放失败";}
        finally{dragging=false;}
    }
    void Pick(object sender,MouseButtonEventArgs e){
        if(Managing)return;
        if(Arranging){ArrangeUp(e);return;}
        origin=null;dragCard=null;
        if(!dragging)HandleCard(e,false);
    }
    void CopyOnly(object sender,MouseButtonEventArgs e)=>HandleCard(e,true);
    void HandleCard(MouseButtonEventArgs e,bool copyOnly){
        if(Arranging||Managing){e.Handled=true;return;}
        if(ItemsControl.ContainerFromElement(Cards,e.OriginalSource as DependencyObject) is ListBoxItem {DataContext: Card card}){
            e.Handled=true;_=Send(card,copyOnly);
        }
    }
    void SavePrefs(string? id=null){
        try{library.Save(id);}
        catch(Exception){Status.Text="无法保存使用记录";}
    }
    internal async Task Send(Card card,bool copyOnly){
        if(busy||Arranging||Managing)return;
        busy=true;
        try{
            bool requested=!copyOnly && library.Paste;
            var target=pasteTarget;
            bool shouldPaste=requested && target!=IntPtr.Zero && Desktop.GetForegroundWindow()==handle;
            var seq=await Desktop.CopyCard(card);
            SavePrefs(card.Id);
            shouldPaste=shouldPaste && Desktop.GetForegroundWindow()==handle && Desktop.IsCodex(target);
            Dismiss(shouldPaste?target:IntPtr.Zero);
            if(requested && (!shouldPaste || !await Desktop.TryPaste(target,seq,handle)) && Desktop.GetClipboardSequenceNumber()==seq)
                tray.ShowBalloonTip(1800,"表情已复制","未能确认 Codex 输入框，请在对话框里按 Ctrl + V。",WF.ToolTipIcon.Info);
        }catch(Exception){Status.Text="复制失败";}
        finally{busy=false;}
    }
    void TrayImport(ImportFrom source){
        if(inDialog||importing||busy||Arranging||Managing||AskingConsent)return;
        Open(false);
        ChooseSource(source);
    }
    DropMenu CreateImportMenu(){
        var menu=new DropMenu(ImportButton,true);
        menu.Option("选择图片","M5 2 H13 Q16 2 16 5 V13 Q16 16 13 16 H5 Q2 16 2 13 V5 Q2 2 5 2 Z M2 12 L6.5 8 L10 11.5 L12.5 9 L16 12.5 M11 6 A1 1 0 1 0 13 6 A1 1 0 1 0 11 6",ImportFiles);
        menu.Option("选择文件夹","M1.5 5 Q1.5 3 3.5 3 H7 L9 5 H14.5 Q16.5 5 16.5 7 V13 Q16.5 15 14.5 15 H3.5 Q1.5 15 1.5 13 Z M2 7.5 H16",(_,_)=>ChooseSource(ImportFrom.Folder));
        menu.Items.Add(new Separator());
        menu.Option("从 QQ 导入","M4 7 C4 0 14 0 14 7 L16 11 Q17 14 14 12 Q13 15 9 15 Q5 15 4 12 Q1 14 2 11 Z M5 15 L4 16 M13 15 L14 16 M7 6 V6.6 M11 6 V6.6 M5 9 Q9 11 13 9",(_,_)=>ChooseSource(ImportFrom.QQ));
        menu.Option("从剪贴板导入","M6 3 H5 Q3 3 3 5 V14 Q3 16 5 16 H13 Q15 16 15 14 V5 Q15 3 13 3 H12 M6 1.5 H12 V5 H6 Z M6.5 9 H11.5 M6.5 12 H10",(_,_)=>ChooseSource(ImportFrom.Clipboard));
        menu.Opened+=(_,_)=>ImportArrow.RenderTransform=new ScaleTransform(1,-1);
        menu.Closed+=(_,_)=>ImportArrow.RenderTransform=Transform.Identity;
        return menu;
    }
    void ImportMenu(object sender,RoutedEventArgs e){
        if(!inDialog&&!importing&&!busy&&!Managing)ImportOptions.ShowBelow();
    }
    async void ChooseSource(ImportFrom source){
        if(inDialog||importing||busy||Managing)return;
        StopPreview();
        inDialog=true;
        ImportWindow? window=null;
        try{
            window=new ImportWindow(source,library){Owner=this,Height=ActualHeight};
            window.Loaded+=async (_,_)=>await window.Start();
            if(window.ShowDialog()!=true)return;
        }catch{Status.Text="无法打开导入窗口";return;}
        finally{inDialog=false;}
        await ImportInputs(window.Confirmed,window.Auto,window.ConfirmedAccount);
    }
    void ImportFiles(object sender,RoutedEventArgs e){
        var dia=new Microsoft.Win32.OpenFileDialog{Title=library.AllowReplies?"导入并用 Codex 识别缩略图":"导入表情",Filter="图片|*.png;*.jpg;*.jpeg;*.gif;*.webp",Multiselect=true};
        inDialog=true;
        try{if(dia.ShowDialog(this)==true)Import(dia.FileNames);}
        finally{inDialog=false;}
    }
    void OnDrop(object sender,DragEventArgs e){
        if(!Managing&&!Arranging&&!dragging&&e.Data.GetData(DataFormats.FileDrop) is string[] paths)Import(paths);
        e.Handled=true;
    }
    internal async void Import(string[] paths)=>await ImportAsync(paths);
    internal Task ImportAsync(string[] paths)=>ImportInputs(paths.Select(StickerInput.File).ToArray(),library.AllowReplies);
    internal async Task ImportInputs(StickerInput[] inputs,bool automatic,StickerAccount? account=null){
        if(Managing||AskingConsent)return;
        if(importing){Status.Text="导入中…";return;}
        importing=true;SortButton.IsEnabled=false;ImportButton.IsEnabled=false;
        var existing=library.All.Select(c=>c.Id).ToArray();
        Hint();
        try{
            var result=await Task.Run(()=>library.CopyInputs(inputs,existing,account));
            library.Refresh();
            Search.Clear();SelectTab(library.Builtins.Count==0?"全部":"我的");Refresh();
            importSummary=$"已导入 {result.ids.Count} 张"+(result.duplicates>0?$"  ·  重复 {result.duplicates} 张":"")+
               (result.denied>0?$"  ·  {result.denied} 张未确认账号登录":"")+
               (result.skipped>result.denied?$"  ·  跳过 {result.skipped-result.denied} 个无效文件":"");
            if(!quitting && automatic && library.AllowReplies && result.ids.Count>0)
                recognition.Enqueue(result.ids);
        }catch(Exception){importSummary="导入中断，请检查图库文件夹";}
        finally{importing=false;SortButton.IsEnabled=true;ImportButton.IsEnabled=true;Hint();}
    }
}
