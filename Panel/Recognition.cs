using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;

namespace ChatStickers;

// Public actions and state changes run on the WPF dispatcher. The model runs off-thread.
internal sealed class Recognition {
    internal const int BatchSize=32;
    readonly Library library;
    readonly string queueFile;
    readonly HashSet<string> pending=new(StringComparer.Ordinal);
    readonly Func<Card[],CancellationToken,Task<Dictionary<string,Caption>>> describe;
    CancellationTokenSource? worker;
    HashSet<string>? liveBatch;
    public int Remaining=>pending.Count;
    public int Done {get;private set;}
    public int Failed {get;private set;}
    public bool Active=>worker!=null;
    public string Error {get;private set;}="";
    public bool Changed {get;private set;}
    public event Action? Updated;
    public Task Completion {get;private set;}=Task.CompletedTask;
    public Recognition(Library l, Func<Card[],CancellationToken,Task<Dictionary<string,Caption>>>? func=null){
        library=l;describe=func??Vision.Describe;
        queueFile=Path.Combine(l.Home,"queue.json");
        if(!library.AllowReplies || !File.Exists(queueFile))return;
        try{
            var saved=JsonSerializer.Deserialize<string[]>(File.ReadAllText(queueFile))??Array.Empty<string>();
            pending.UnionWith(saved);Prune();
        }catch(Exception e)when(e is IOException or JsonException or UnauthorizedAccessException){
            Error="无法读取队列，请补打标签";
        }
    }
    IEnumerable<Card> Missing()=>library.All.Where(c=>c.Group=="我的"&&c.Info==null);
    void Prune()=>pending.IntersectWith(Missing().Select(c=>c.Id));
    bool Save(){
        try{TagStore.WriteJson(queueFile,pending.ToArray());return true;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            Error="无法写入识别队列";Updated?.Invoke();return false;
        }
    }
    public void Stop(){worker?.Cancel();}
    public void Disable(){
        Stop();
        Error="";
        Done=Failed=0;
        liveBatch?.Clear();
        pending.Clear();
        if(File.Exists(queueFile))Save();
    }
    // A result for a removed card must not recreate tags, even after a quick re-import.
    internal bool Forget(HashSet<string> ids){
        liveBatch?.ExceptWith(ids);
        if(pending.RemoveWhere(ids.Contains)==0)return true;
        if(pending.Count==0)Error="";
        return Save();
    }
    public void Fill()=>Enqueue(Missing().Select(x=>x.Id));
    public void Enqueue(IEnumerable<string> keys){
        if(!library.AllowReplies)return;
        pending.UnionWith(keys);
        Prune();
        if(Save())Start();
    }
    public void Start(){
        if(!library.AllowReplies || Active || pending.Count==0)return;
        Done=Failed=0;Error="";
        worker=new CancellationTokenSource();
        Completion=Pump(worker);
    }
    async Task Pump(CancellationTokenSource state){
        var token=state.Token;
        try {
            Updated?.Invoke();
            while(library.AllowReplies && pending.Count>0){
                token.ThrowIfCancellationRequested();
                var batch=Missing().Where(c=>pending.Contains(c.Id)).Take(BatchSize).ToArray();
                if(batch.Length==0){Prune();Save();break;}
                liveBatch=batch.Select(c=>c.Id).ToHashSet();
                var result=await Task.Run(()=>describe(batch,token),token);
                token.ThrowIfCancellationRequested();
                if(!library.AllowReplies)return;
                foreach(var card in batch){
                    if(!liveBatch.Contains(card.Id))continue;
                    if(result.TryGetValue(card.Id,out var info)){
                        library.Store.Put(card.Id,info);
                        library.All.FirstOrDefault(x=>x.Id==card.Id)?.SetInfo(info);
                        Done++;Changed=true;
                    }else Failed++;
                    pending.Remove(card.Id);
                }
                if(!Save())break;
                Updated?.Invoke();
                Changed=false;
                if(liveBatch.Count!=0&&result.Count==0){Error="本批未识别成功";break;}
            }
        }catch(OperationCanceledException){Error="已暂停";}
         catch(TagException e){Error=e.Message;}
         catch(Exception e){Error=e switch{
             IOException or UnauthorizedAccessException=>"无法读写本地文件",
             JsonException=>"识别结果无法解析",_=>"识别中断，请重试"};}
        finally{liveBatch=null;state.Dispose();worker=null;Updated?.Invoke();Changed=false;}
    }
}
