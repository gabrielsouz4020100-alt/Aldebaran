using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

public static class ChatGptClient
{
    public static string Home(int profile)
    {
        if(profile<0)throw new ArgumentOutOfRangeException(nameof(profile));
        if(profile==0)return Environment.GetEnvironmentVariable("CODEX_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Aldebaran","Profiles",profile.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    static ProcessStartInfo Info(string folder,int profile)
    {
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Programs\OpenAI\Codex\bin\codex.exe");
        if(!File.Exists(exe)) throw new InvalidOperationException("Instale ou abra o Codex para entrar com o ChatGPT.");
        var info=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder,
            RedirectStandardError=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
        foreach(var env in new[]{"OPENAI_API_KEY","CODEX_API_KEY","FREELLMAPI_API_KEY","NVIDIA_API_KEY","ANTHROPIC_API_KEY","OPENAI_BASE_URL"})
            info.Environment.Remove(env);
        if(profile!=0){
            info.Environment["CODEX_HOME"]=Directory.CreateDirectory(Home(profile)).FullName;
            info.Environment.Remove("CODEX_ACCESS_TOKEN");
            info.Environment.Remove("CODEX_AUTH_JSON");
        }
        return info;
    }

    static async Task<(int exit,string output,string error)> Run(ProcessStartInfo info,string? input,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var p=Process.Start(info)??throw new InvalidOperationException("Codex indisponível.");
        using var reg=token.Register(()=>{try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){}});
        var output=p.StandardOutput.ReadToEndAsync(token);
        var error=p.StandardError.ReadToEndAsync(token);
        if(input!=null) await p.StandardInput.WriteLineAsync(input);
        p.StandardInput.Close();
        await p.WaitForExitAsync(token);
        return (p.ExitCode,await output,await error);
    }

    public static async Task<bool> SignedIn(CancellationToken token,int profile=0)
    {
        var info=Info(Path.GetTempPath(),profile);
        info.ArgumentList.Add("login");
        info.ArgumentList.Add("status");
        var r=await Run(info,null,token);
        return r.exit==0 && (r.output+r.error).Contains("using ChatGPT",StringComparison.OrdinalIgnoreCase);
    }

    public static async Task Login(CancellationToken token,int profile=0)
    {
        if(await SignedIn(token,profile)) return;
        var info=Info(Path.GetTempPath(),profile);
        info.ArgumentList.Add("login");
        var r=await Run(info,null,token);
        if(r.exit!=0 || !await SignedIn(token,profile)) throw new InvalidOperationException("Login com o ChatGPT não concluído.");
    }

    public static string[] Models(int profile=0)
    {
        try{
            var path=Path.Combine(Home(profile),"models_cache.json");
            using var doc=JsonDocument.Parse(File.ReadAllText(path));
            return ["padrão",..doc.RootElement.GetProperty("models").EnumerateArray()
                .Where(m=>m.GetProperty("visibility").GetString()=="list")
                .Select(m=>m.GetProperty("slug").GetString()!)
                .Where(id=>Regex.IsMatch(id,@"^gpt-[a-z0-9.-]+$")).Distinct()];
        }catch{return ["padrão"];}
    }
    public static async Task<Step> Plan(Config cfg,string prompt,Frame? frame,CancellationToken token)
    {
        SecuritySupervisor.Check(cfg);
        if(frame!=null && !cfg.Screen) throw new InvalidOperationException("Captura bloqueada.");
        if(!await SignedIn(token,cfg.Profile)) throw new InvalidOperationException("Use Conectar ChatGPT em Motor e conta.");
        var temp=Directory.CreateTempSubdirectory("Aldebaran-");
        var image=Path.Combine(temp.FullName,"window.jpg");
        try{
            var info=Info(temp.FullName,cfg.Profile);
            foreach(var arg in new[]{"exec","--ignore-user-config","--ephemeral","--skip-git-repo-check","--sandbox","read-only",
                "--color","never","-c","web_search=\"disabled\"","-c","model_reasoning_effort=\"low\""})
                info.ArgumentList.Add(arg);
            foreach(var feature in new[]{"apps","plugins","computer_use","browser_use","shell_tool","unified_exec","multi_agent"}){
                info.ArgumentList.Add("--disable");info.ArgumentList.Add(feature);
            }
            if(cfg.Model!="padrão"){
                if(!Regex.IsMatch(cfg.Model,@"^gpt-[a-z0-9.-]+$")) throw new InvalidOperationException("Modelo GPT inválido.");
                info.ArgumentList.Add("--model");info.ArgumentList.Add(cfg.Model);
            }
            if(frame!=null){
                await File.WriteAllBytesAsync(image,Convert.FromBase64String(frame.Jpeg),token);
                info.ArgumentList.Add("--image");info.ArgumentList.Add(image);
            }
            info.ArgumentList.Add("-");
            var r=await Run(info,"Classifique a solicitação. Não use ferramentas. Responda apenas com o JSON pedido.\n"+prompt,token);
            if(r.exit!=0) throw new InvalidOperationException("O Codex não respondeu. Confira a conta, os limites e o modelo selecionado.");
            var json=r.output.Trim();
            if(json.StartsWith("```json") && json.EndsWith("```")) json=json[7..^3];
            return JsonSerializer.Deserialize<Step>(json)??throw new JsonException();
        }finally{
            if(File.Exists(image)) File.Delete(image);
            if(!temp.EnumerateFileSystemInfos().Any()) temp.Delete();
        }
    }
}
