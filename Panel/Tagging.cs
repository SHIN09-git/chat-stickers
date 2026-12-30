using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ChatStickers;

// Names mirror the schema consumed by both the desktop panel and the Python skill.
internal record Caption(string text,string meaning,string[] emotions,string[] scenes,string[] tags) {
    internal string SearchText=>string.Join(" ",text,meaning,string.Join(" ",emotions),string.Join(" ",scenes),string.Join(" ",tags));

    static string Clean(string? s,int limit=80){
        var v=Regex.Replace(s??"", @"[\p{C}\s]+"," ").Trim();
        if(v.Length>limit) v=v.Substring(0,limit);
        return v;
    }
    static string[] Words(string[]? input,int count,int limit) =>
        (input??Array.Empty<string>()).Select(x=>Clean(x,limit)).Where(s=>s.Length!=0).Distinct().Take(count).ToArray();
    static Caption? Validate(Caption? c){
        if(c==null)return null;
        var clean=new Caption(Clean(c.text,128),Clean(c.meaning),Words(c.emotions,4,12),Words(c.scenes,5,42),Words(c.tags,12,20));
        return clean.meaning.Length>0 && clean.emotions.Length>0 && clean.scenes.Length>0 && clean.tags.Length>0?clean:null;
    }
    public static Caption? Read(JsonElement obj){
        try{return Validate(obj.Deserialize<Caption>());}
        catch(JsonException){return null;}
    }
    // Only the wire format is compact. Keep the same typed JSON on disk for both pickers.
    public static Caption? ReadRow(string row,out int index){
        index=0;
        var cells=row.Split('|',StringSplitOptions.TrimEntries);
        if(!int.TryParse(cells[0],out index)||cells.Length<6)return null;
        static string[] List(string value)=>value.Split(new[]{' ','、',',','，',';','；','\t','　'},StringSplitOptions.RemoveEmptyEntries);
        return Validate(new Caption(string.Join("|",cells[1..^4]),cells[^4],List(cells[^3]),List(cells[^2]),List(cells[^1])));
    }
}

internal sealed class TagStore {
    readonly string dir;
    readonly Dictionary<string,Caption> cache=new();
    public TagStore(string home){dir=Directory.CreateDirectory(Path.Combine(home,"tags")).FullName;}
    internal static void WriteJson(string path,object data){
        var tmp=path+".tmp";
        File.WriteAllText(tmp,JsonSerializer.Serialize(data),new UTF8Encoding(false));
        File.Move(tmp,path,true);
    }
    public Caption? Get(string id){
        if(cache.TryGetValue(id,out var hit))return hit;
        var file=Path.Combine(dir,id+".json");
        if(!File.Exists(file))return null;
        try{
            using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
            var c=Caption.Read(doc.RootElement);
            if(c!=null)cache[id]=c;
            return c;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    internal void Evict(string id)=>cache.Remove(id);
    public void Put(string id,Caption data){
        WriteJson(Path.Combine(dir,id+".json"),data);
        cache[id]=data;
    }
}

internal sealed class TagException(string message):Exception(message);
internal static class Vision {
    static readonly string Bin=AppContext.BaseDirectory;
    static readonly string[] Arguments={"exec","--ephemeral","--ignore-user-config","--no-subagents","--no-read-memories","--web-search","disabled","--skip-git-repo-check","--sandbox","read-only","--effort","low","--disable","shell_tool","--disable","unified_exec","--disable","plugins","--disable","apps","--disable","hooks","--disable","image_generation","--disable","view_image","--disable","multi_agent_v2","-c","project_doc_max_bytes=0","--color","never"};
    static ProcessStartInfo StartInfo(string work) {
        string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","OpenAI","Codex","bin","codex.exe");
        if(!File.Exists(exe))throw new TagException("未找到本机 Codex 客户端");
        var info=new ProcessStartInfo(exe){
            WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        foreach(var name in new[]{"CODEX_HOME","HTTPS_PROXY","HTTP_PROXY","ALL_PROXY","NO_PROXY"}){
            var val=Environment.GetEnvironmentVariable(name,EnvironmentVariableTarget.User);
            if(!string.IsNullOrEmpty(val)) info.Environment[name]=val;
        }
        foreach(var name in new[]{"OPENAI_API_KEY","OPENAI_BASE_URL","CODEX_API_KEY","OPENAI_ORG_ID","OPENAI_PROJECT_ID"})
            info.Environment.Remove(name);
        return info;
    }
    static async Task<(int code,string response,string errors)> Run(ProcessStartInfo info,string input,CancellationToken token){
        token.ThrowIfCancellationRequested();
        using var proc=new Process{StartInfo=info};
        if(!proc.Start())throw new TagException("Codex 启动失败");
        using var registration=token.Register(()=>{
            try{if(!proc.HasExited)proc.Kill(true);}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        });
        var output=proc.StandardOutput.ReadToEndAsync(token);
        var error=proc.StandardError.ReadToEndAsync(token);
        if(input.Length>0)await proc.StandardInput.WriteAsync(input.AsMemory(),token);
        proc.StandardInput.Close();
        await proc.WaitForExitAsync(token);
        return (proc.ExitCode,await output,await error);
    }
    // Write only anonymous, bounded, re-encoded pixels. No paths, original names or EXIF in model input.
    internal static bool Prepare(Card card,string dest){
        using var file=File.OpenRead(card.FileName);
        if(file.Length>20*1024*1024 || !("u-"+Convert.ToHexString(SHA256.HashData(file))[..16]).Equals(card.Id,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        if(Motion.Supported(card.FileName)){
            using var source=new Motion(card.FileName);
            Motion.SavePng(source.ContactSheet(),dest);
            return source.Animated;
        }
        var bitmap=Library.Read(card.FileName,320);
        var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        var stride=converted.PixelWidth*4;
        var pixels=new byte[stride*converted.PixelHeight];converted.CopyPixels(pixels,stride,0);
        var flat=BitmapSource.Create(converted.PixelWidth,converted.PixelHeight,96,96,PixelFormats.Bgra32,null,pixels,stride);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(flat));
        using var stream=File.Create(dest);png.Save(stream);return false;
    }
    internal static Dictionary<string,Caption> Parse(string raw,IReadOnlyList<Card> inputs){
        using var json=JsonDocument.Parse(raw);
        if(!json.RootElement.TryGetProperty("items",out var entries)||entries.ValueKind!=JsonValueKind.Array)
            throw new TagException("识别结果格式异常");
        var seen=new HashSet<int>();
        var result=new Dictionary<string,Caption>();
        foreach(var item in entries.EnumerateArray()){
            if(item.ValueKind!=JsonValueKind.String)continue;
            var caption=Caption.ReadRow(item.GetString()!,out int ix);
            if(ix<1||ix>inputs.Count)continue;
            string id=inputs[ix-1].Id;
            if(!seen.Add(ix)){result.Remove(id);continue;}
            if(caption!=null)result[id]=caption;
        }
        return result;
    }
    public static async Task<Dictionary<string,Caption>> Describe(Card[] batch,CancellationToken cancellation){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(batch.Length>10?5:3));
        var token=timeout.Token;
        var work=Directory.CreateTempSubdirectory("StickerVision-").FullName;
        try{
            var auth=StartInfo(work);
            auth.ArgumentList.Add("login");auth.ArgumentList.Add("status");
            var status=await Run(auth,"",token);
            if(status.code!=0||!(status.response+status.errors).Contains("Logged in using ChatGPT",StringComparison.OrdinalIgnoreCase))
                throw new TagException("请先登录 Codex 的 ChatGPT 账号");
            var info=StartInfo(work);
            foreach(var a in Arguments)info.ArgumentList.Add(a);
            // Scope the classification profile to this child process only.
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("model_instructions_file="+JsonSerializer.Serialize(Path.Combine(Bin,"tag-prompt.txt")));
            info.ArgumentList.Add("-c");info.ArgumentList.Add("skills.include_instructions=false");
            info.ArgumentList.Add("-c");info.ArgumentList.Add("skills.max_context_tokens=1");
            info.ArgumentList.Add("--output-schema");info.ArgumentList.Add(Path.Combine(Bin,"tag-schema.json"));
            var inputs=new List<Card>();
            var moving=new List<int>();
            foreach(var card in batch){
                token.ThrowIfCancellationRequested();
                var path=Path.Combine(work,(inputs.Count+1)+".png");
                try{ if(Prepare(card,path))moving.Add(inputs.Count+1); }
                catch(Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or FormatException){ continue; }
                inputs.Add(card);
            }
            if(inputs.Count==0)return new();
            var sheet=StickerSheet.Pack(work,inputs.Count,moving);
            // The reply indexes the numbered layout, which may differ from import order.
            var ordered=sheet.InDisplayOrder(inputs);
            var motionIds=sheet.MovingNumbers();
            foreach(string path in sheet.Files){
                info.ArgumentList.Add("-i");info.ArgumentList.Add(path);
            }
            info.ArgumentList.Add("-");
            var prompt=$"共{inputs.Count}张，请按编号依次标注。";
            if(motionIds.Length>0)prompt+=string.Join("、",motionIds)+"号为动图。";
            var result=await Run(info,prompt,token);
            if(result.code!=0){
                var error=result.errors;
                if(error.Contains("usage limit",StringComparison.OrdinalIgnoreCase)||error.Contains("rate limit",StringComparison.OrdinalIgnoreCase))
                    throw new TagException("Codex 额度或频率受限");
                throw new TagException("Codex 暂时不可用，请检查网络或登录");
            }
            return Parse(result.response,ordered);
        }catch(OperationCanceledException) when(!cancellation.IsCancellationRequested){
            throw new TagException("识别超时");
        }finally{
            try{
                foreach(var f in Directory.EnumerateFiles(work,"*.png"))File.Delete(f);
                Directory.Delete(work,false);
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        }
    }
}
