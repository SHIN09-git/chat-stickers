using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace ChatStickers;

internal partial class ImportWindow {
    readonly DispatcherTimer checkLogins=new(){Interval=TimeSpan.FromSeconds(5)};
    bool polling;
    bool Client=>source==ImportFrom.QQ;
    bool Available=>!Client||current?.Account!=null;
    string? selectedRoot;
    internal StickerAccount? ConfirmedAccount {get;private set;}

#if DEBUG
    internal List<StickerFolder>? TestFolders;
#endif
    List<StickerFolder> LoggedIn(){
        try{
#if DEBUG
            if(TestFolders!=null)return TestFolders.Where(f=>f.Account?.Active()==true).ToList();
#endif
            return StickerSources.DiscoverQQ(selectedRoot);
        }catch{return new();}
    }
    internal async Task Start(){
        if(source==ImportFrom.Clipboard){PasteNow(this,new RoutedEventArgs());return;}
        if(source==ImportFrom.Folder){BrowseFolder(this,new RoutedEventArgs());return;}
        checkLogins.Tick+=async (_,_)=>await RefreshAccounts(false);
        await RefreshAccounts(true);
        if(!lifetime.IsCancellationRequested)checkLogins.Start();
    }

    // Only poll while this dialog is open. Reuse the grid when the account is unchanged.
    internal async Task RefreshAccounts(bool reload,bool fromBrowse=false){
        if(!Client||loading||!reload&&polling)return;
        var before=current;
        if(reload){loading=true;UpdateControls();}
        else polling=true;
        var next=await Task.Run(LoggedIn);
        if(reload)loading=false;else polling=false;
        if(lifetime.IsCancellationRequested||loading||before!=current)return;
        folders=next;
        var target=folders.FirstOrDefault(f=>f==current)??folders.FirstOrDefault();
        bool selected=false;
        if(fromBrowse&&selectedRoot!=null){
            var match=folders.FirstOrDefault(f=>f.Folder.StartsWith(selectedRoot.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)
                ||selectedRoot.StartsWith(f.Account!.Home+"\\",StringComparison.OrdinalIgnoreCase)
                ||selectedRoot.Equals(f.Account.Home,StringComparison.OrdinalIgnoreCase));
            if(match!=null){target=match;selected=true;}
        }
        if(reload||target!=current)await Switch(target);
        else UpdateAccountControls();
        if(fromBrowse&&!selected)UpdateControls("该目录没有检测到已登录的账号");
    }

    void UpdateAccountControls(){
        AccountName.Text=current?.Label??(Client?(loading?"正在检测登录状态":"本机账号"):"本地图片");
        LoginState.Visibility=ActiveDot.Visibility=Client&&Available?Visibility.Visible:Visibility.Collapsed;
        Accounts.IsHitTestVisible=Accounts.Focusable=folders.Count>1&&!loading;
        Arrow.Visibility=folders.Count>1?Visibility.Visible:Visibility.Collapsed;
        Rescan.Visibility=Client||current!=null?Visibility.Visible:Visibility.Collapsed;
        Browse.IsEnabled=Rescan.IsEnabled=!loading;
        Paste.IsEnabled=Available&&!loading;
    }

    // Recheck before showing a different cache and immediately before confirming.
    async Task<bool> CheckLogin(StickerFolder? folder){
        if(!Client)return true;
        if(folder?.Account is not {} account)return false;
        loading=true;
        UpdateSelection();
        bool active=await Task.Run(account.Active);
        loading=false;
        if(lifetime.IsCancellationRequested)return false;
        if(active){UpdateSelection();return true;}
        folders.Remove(folder);
        await Switch(null);
        UpdateControls("登录状态已变化，请刷新后重新选择");
        return false;
    }
}
