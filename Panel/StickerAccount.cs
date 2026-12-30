using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace ChatStickers;

// The client must be using this particular profile in the current Windows session.
// Query file ownership only. Never read a database or ask Restart Manager to stop an app.
internal sealed record StickerAccount(string Home) {
    static readonly string[] Markers={@"nt_qq\nt_db\emoji.db",@"nt_qq\nt_db\settings.db",@"nt_qq\nt_db\profile_info.db"};

    static readonly int session=CurrentSession();
    static int CurrentSession(){using var p=Process.GetCurrentProcess();return p.SessionId;}
    internal bool MatchesClient(string name,string company,int windowsSession){
        if(windowsSession!=session ||
           !(company.Contains("Tencent",StringComparison.OrdinalIgnoreCase)||company.Contains("腾讯")))return false;
        return name.ToLowerInvariant() is "qq" or "qqnt";
    }
    bool Matches(Owner owner){
        if(owner.Session!=session)return false;
        try{
            using var p=Process.GetProcessById(owner.Id);
            long start=((long)owner.Start.dwHighDateTime<<32)|(uint)owner.Start.dwLowDateTime;
            return p.StartTime.ToFileTimeUtc()==start && !p.HasExited &&
                MatchesClient(p.ProcessName,p.MainModule?.FileVersionInfo.CompanyName??"",p.SessionId);
        }catch(Exception){return false;}
    }

#if DEBUG
    internal static Func<StickerAccount,bool>? TestLogin;
#endif
    internal bool Active(){
        try{
            if(!StickerSources.SafeDirectory(Home))return false;
#if DEBUG
            if(TestLogin!=null)return TestLogin(this);
#endif
            var files=Markers.Select(rel=>Path.Combine(Home,rel)).Where(f=>
                StickerSources.SafeDirectory(Path.GetDirectoryName(f)!) && File.Exists(f) &&
                (File.GetAttributes(f)&(FileAttributes.ReparsePoint|FileAttributes.Offline))==0).ToArray();
            if(files.Length==0||RmStartSession(out uint handle,0,new StringBuilder(33))!=0)return false;
            try{
                if(RmRegisterResources(handle,(uint)files.Length,files,0,IntPtr.Zero,0,IntPtr.Zero)!=0)return false;
                uint count=8;
                for(int i=0;i<2;i++){
                    var owners=new Owner[count];
                    int rc=RmGetList(handle,out uint required,ref count,owners,out _);
                    if(rc==0)return owners.Take((int)count).Any(Matches);
                    if(rc!=234||required>128)return false;
                    count=required;
                }
                return false;
            }finally{RmEndSession(handle);}
        }catch(Exception){return false;}
    }

    // A manual file, drag or pasted path into a known client cache gets the same check.
    internal static StickerAccount? CacheOwner(string? path){
        if(string.IsNullOrEmpty(path))return null;
        string full=Path.GetFullPath(path);
        int index=full.IndexOf(@"\nt_qq\nt_data\Emoji\",StringComparison.OrdinalIgnoreCase);
        return index>=2?new StickerAccount(full[..index]):null;
    }
    internal bool Same(StickerAccount other)=>
        Home.Equals(other.Home,StringComparison.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Owner {
        public int Id;
        public FILETIME Start;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string Service;
        public uint Type,Status,Session;
        public int Restartable;
    }
    [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]
    static extern int RmStartSession(out uint handle,uint flags,StringBuilder key);
    [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]
    static extern int RmRegisterResources(uint h,uint count,string[] files,uint apps,IntPtr processes,uint services,IntPtr names);
    [DllImport("rstrtmgr.dll")]
    static extern int RmGetList(uint h,out uint needed,ref uint count,[Out]Owner[] users,out uint reasons);
    [DllImport("rstrtmgr.dll")]
    static extern int RmEndSession(uint h);
}

// A scan and a confirmed import each start a new check, independent of the UI.
// Recheck during long batches without querying Windows once per picture.
internal sealed class ImportAccess(StickerAccount? current) {
    readonly Dictionary<string,(long Checked,bool Allowed)> checks=new(StringComparer.OrdinalIgnoreCase);
    internal bool Allows(StickerInput input){
        // Unsupported client caches must not be reclassified as ordinary folders
        // just because the corresponding account integration has been removed.
        if(input.FileName!=null){
            var path=Path.GetFullPath(input.FileName);
            if(path.Contains(@"\business\emoticon\",StringComparison.OrdinalIgnoreCase)||
               path.Contains(@"\FileStorage\CustomEmotion\",StringComparison.OrdinalIgnoreCase))return false;
        }
        var owner=StickerAccount.CacheOwner(input.FileName);
        if(current!=null && owner!=null && !current.Same(owner))return false;
        var account=current??owner;
        if(account==null)return true;
        string key=account.Home;
        if(checks.TryGetValue(key,out var previous)&&Environment.TickCount64-previous.Checked<1500)return previous.Allowed;
        bool allowed=account.Active();
        checks[key]=(Environment.TickCount64,allowed);
        return allowed;
    }
}
