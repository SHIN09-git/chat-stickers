using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace ChatStickers;

internal partial class ImportWindow:Window {
    readonly ImportFrom source;
    readonly string[] existing;
    readonly CancellationTokenSource lifetime=new();
    List<StickerFolder> folders=new();
    StickerFolder? current;
    int skipped,duplicates,denied;
    readonly List<ImportTile> added=new();
    bool loading;
    readonly Marquee marquee;
    internal bool BeginBox(Point start,bool toggle=false)=>marquee.Begin(start,toggle);
    internal void MoveBox(Point p)=>marquee.Move(p);
    internal void FinishBox(bool cancel=false)=>marquee.Finish(cancel);
    CancellationTokenSource? animation;
    internal StickerInput[] Confirmed {get;private set;}=Array.Empty<StickerInput>();
    internal bool Auto=>Recognize.IsChecked==true;
    internal ImportWindow(ImportFrom kind,Library library){
        InitializeComponent();
        source=kind;
        marquee=new Marquee(SelectionSurface,GridView,SelectionBox,()=>!loading,()=>animation?.Cancel());
        existing=library.All.Select(x=>x.Id).ToArray();
        Recognize.IsChecked=library.Automatic;
        Recognize.IsEnabled=library.Automatic;
        if(!library.Automatic){
            Recognize.ToolTip="可在表情库首页开启 Codex 自动识别";
            ToolTipService.SetShowOnDisabled(Recognize,true);
        }
        Heading.Text=Client?"从 QQ 导入":"导入表情";
        if(Client){Browse.Content="选目录";Browse.ToolTip="定位 QQ 数据目录，仅显示已登录账号";}
        SourceInitialized+=(_,_)=>Desktop.RoundCorners(new WindowInteropHelper(this).Handle);
        Deactivated+=(_,_)=>FinishBox(cancel:true);
        Closed+=(_,_)=>{checkLogins.Stop();FinishBox(cancel:true);lifetime.Cancel();animation?.Cancel();};
        UpdateControls();
    }
    void StartDrag(object sender,MouseButtonEventArgs e){if(e.ButtonState==MouseButtonState.Pressed)DragMove();}
    void Cancel(object sender,RoutedEventArgs e)=>Close();
    async void Accept(object sender,RoutedEventArgs e){
        if(loading||GridView.SelectedItems.Count==0||!Available||!await CheckLogin(current))return;
        ConfirmedAccount=current?.Account;
        Confirmed=SelectedInputs();
        DialogResult=true;
    }
    internal StickerInput[] SelectedInputs(){
        var selected=GridView.SelectedItems.Cast<ImportTile>();
        if(Client){
            // The local library shows the last copy first. Preserve the grid order after importing.
            var set=selected.ToHashSet();
            selected=GridView.Items.Cast<ImportTile>().Where(set.Contains).Reverse();
        }
        return selected.Select(t=>t.Input).ToArray();
    }
    void KeyboardInput(object sender,KeyEventArgs e){
        if(marquee.Active){
            if(e.Key==Key.Escape)FinishBox(cancel:true);
            e.Handled=true;return;
        }
        if(e.Key==Key.Escape){Close();e.Handled=true;}
        else if(e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.Control){
            PasteNow(this,e);e.Handled=true;
        }
    }
    void SelectAll(object sender,RoutedEventArgs e){
        if(All.IsChecked==true)GridView.SelectAll();else GridView.UnselectAll();
    }
    void Selection(object sender,SelectionChangedEventArgs e)=>UpdateSelection();
    void UpdateSelection(){
        int total=GridView.Items.Count,n=GridView.SelectedItems.Count;
        All.IsChecked=n>0&&n==total;
        All.IsEnabled=!loading&&total>0;
        Confirm.Content=n==0?"导入":$"导入 {n} 张";
        Confirm.IsEnabled=Available&&!loading&&n>0;
    }
    void UpdateControls(string? message=null){
        var total=GridView.Items.Count;
        UpdateAccountControls();
        Empty.Visibility=total==0?Visibility.Visible:Visibility.Collapsed;
        EmptyText.Text=loading?(Client&&current==null?"正在检测登录状态…":"正在查找表情…"):
            !Available?"未检测到已登录的 QQ 账号":denied>0?"无法访问所选表情缓存":
            duplicates>0&&skipped==0?"表情已在库中":skipped>0?"这里的表情无法直接读取":
            current!=null?"没有可导入的图片":"等待添加图片";
        Tip.Text=loading?"":!Available?"登录后会自动刷新，也可以手动选择数据目录":
            "可粘贴图片，也可以拖入图片文件";
        Summary.Text=loading?"扫描中…":message??(!Available?"":
            total+" 张可选"+(duplicates>0?$"  ·  已跳过 {duplicates} 张重复图":"")+
            (skipped>0?$"  ·  {skipped} 个不可读":"")+(denied>0?$"  ·  {denied} 个无法访问":""));
        UpdateSelection();
    }
    void ChooseAccount(object sender,RoutedEventArgs e){
        if(loading||folders.Count<2)return;
        var menu=new DropMenu(Accounts);
        foreach(var folder in folders){
            var item=new MenuItem{Header=folder.Label,IsChecked=folder==current};
            item.Click+=async (_,_)=>{if(folder!=current)await Switch(folder);};
            menu.Items.Add(item);
        }
        menu.ShowBelow();
    }
    async void Reload(object sender,RoutedEventArgs e){
        if(loading)return;
        if(Client)await RefreshAccounts(true);else if(current!=null)await Switch(current);
    }
    internal async Task Switch(StickerFolder? folder){
        if(loading)return;
        if(folder!=null&&!await CheckLogin(folder))return;
        FinishBox(cancel:true);
        if(Client && current!=folder)added.Clear();
        var selected=GridView.SelectedItems.Cast<ImportTile>()
            .Where(t=>current==folder||added.Contains(t)).Select(t=>t.Input.Expected).ToHashSet();
        current=folder;
        animation?.Cancel();
        GridView.Items.Clear();skipped=duplicates=denied=0;
        foreach(var tile in added)GridView.Items.Add(tile);
        if(folder!=null)await Add(folder.Images(lifetime.Token),false);
        if(lifetime.IsCancellationRequested)return;
        foreach(ImportTile tile in GridView.Items)
            if(selected.Contains(tile.Input.Expected))GridView.SelectedItems.Add(tile);
        if(Client&&GridView.Items.Count>0)GridView.ScrollIntoView(GridView.Items[0]);
        UpdateControls();
    }
    async void BrowseFolder(object sender,RoutedEventArgs e){
        if(loading)return;
        var dialog=new Microsoft.Win32.OpenFolderDialog{Title=Client?"选择 QQ 数据目录":"选择表情文件夹"};
        try{
            if(dialog.ShowDialog(this)==true){
                var path=dialog.FolderName;
                if(Client){
                    if(!StickerSources.SafeDirectory(path))throw new IOException();
                    selectedRoot=path;
                    await RefreshAccounts(true,true);
                }else await Switch(StickerSources.Manual(path));
            }
        }catch{UpdateControls("请选择本机表情文件夹");}
    }
    internal async Task Add(IEnumerable<StickerInput> files,bool select,bool bitmapOnly=false){
        if(loading||!Available)return;
        FinishBox(cancel:true);
        loading=true;UpdateControls();
        var token=lifetime.Token;
        string? message=null;
        try{
            var known=existing.Concat(GridView.Items.Cast<ImportTile>().Select(x=>x.Input.Expected!)).ToArray();
            var account=current?.Account;
            var batch=await Task.Run(()=>ImportBatch.Scan(files,known,token,account),token);
            if(token.IsCancellationRequested)return;
            skipped+=batch.Skipped;duplicates+=batch.Duplicates;
            denied+=batch.Denied;
            foreach(var tile in batch.Tiles){
                GridView.Items.Add(tile);
                if(select){added.Add(tile);GridView.SelectedItems.Add(tile);}
            }
            if(select && batch.Tiles.Count>0){
                GridView.ScrollIntoView(batch.Tiles.Last());
                if(bitmapOnly)message="剪贴板仅提供了静态图片";
            }else if(select)message=batch.Denied>0?"请确认当前账号已登录":batch.Duplicates>0?"图片已添加":"没有可读取的图片";
        }catch(OperationCanceledException){}
        catch{message="无法读取，请重试或选择其他文件夹";}
        finally{loading=false;if(!token.IsCancellationRequested)UpdateControls(message);}
    }
    async void PasteNow(object sender,RoutedEventArgs e){
        if(loading||!Available)return;
        try{await Receive(Clipboard.GetDataObject());}
        catch{UpdateControls("剪贴板暂不可用，请重试");}
    }
    async void DropFiles(object sender,DragEventArgs e){
        e.Handled=true;
        if(!loading)await Receive(e.Data);
    }
    internal async Task Receive(IDataObject? obj){
        if(loading||!Available)return;
        try{
            if(obj!=null){
                var files=StickerInput.Transfer(obj,out bool bitmapOnly,current?.Account);
                if(files.Count>0){await Add(files,true,bitmapOnly);return;}
            }
            UpdateControls("没有可用图片，请选择已保存的文件");
        }catch{UpdateControls("无法读取图片，请选择已保存的文件");}
    }
    void Leave(object sender,MouseEventArgs e)=>animation?.Cancel();
    async void Hover(object sender,MouseEventArgs e){
        animation?.Cancel();
        if(marquee.Active || sender is not ListBoxItem {DataContext:ImportTile {Animated:true} tile} item ||
            item.Template.FindName("Thumb",item) is not Image img)return;
        using var source=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        animation=source;
        var token=source.Token;
        try{
            await Task.Delay(100,token);
            await Motion.Play(()=>{
                var data=tile.Input.Read();
                return new Motion(data.Bytes,data.Extension);
            },picture=>img.SetCurrentValue(Image.SourceProperty,picture),token);
        }catch(OperationCanceledException){}
        catch{Summary.Text="无法预览这张动图";}
        finally{
            if(ReferenceEquals(item.DataContext,tile))img.SetCurrentValue(Image.SourceProperty,tile.Thumbnail);
            if(animation==source)animation=null;
        }
    }
}
