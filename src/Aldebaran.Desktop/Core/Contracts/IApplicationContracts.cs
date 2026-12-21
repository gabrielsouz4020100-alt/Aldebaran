namespace Aldebaran.Desktop.Core;

public record Provider(string Name, string Url, string Example, bool Remote=false, bool Claude=false,string? KeyVariable=null)
{
    public bool Router => KeyVariable=="FREELLMAPI_API_KEY";
    public bool ChatGPT => Url=="codex://local";
    public string GetKey(string manual)
    {
        if(!string.IsNullOrWhiteSpace(manual) || KeyVariable==null) return manual.Trim();
        return (Environment.GetEnvironmentVariable(KeyVariable,EnvironmentVariableTarget.User)
            ?? Environment.GetEnvironmentVariable(KeyVariable) ?? "").Trim();
    }
    public static readonly Provider[] All = [
        new("ChatGPT", "codex://local", "padrão", true),
        new("FreeLLMAPI", "http://127.0.0.1:31415/v1/chat/completions", "auto", true, KeyVariable:"FREELLMAPI_API_KEY"),
        new("FreeLLMAPI B", "http://127.0.0.1:31416/v1/chat/completions", "auto", true, KeyVariable:"FREELLMAPI_API_KEY"),
        new("NVIDIA NIM", "https://integrate.api.nvidia.com/v1/chat/completions", "meta/llama-3.2-11b-vision-instruct", true, KeyVariable:"NVIDIA_API_KEY"),
        new("Ollama", "http://127.0.0.1:11434/v1/chat/completions", "gemma3:4b"),
        new("LM Studio", "http://127.0.0.1:1234/v1/chat/completions", ""),
        new("OpenAI", "https://api.openai.com/v1/chat/completions", "gpt-4o-mini", true),
        new("Anthropic", "https://api.anthropic.com/v1/messages", "claude-sonnet-4-6", true, true)
    ];
}
public record Config(Provider Provider,string Model,string Key,bool External,bool Screen,bool Mouse,bool Keyboard,int Profile=0);
public record Frame(string Jpeg,int Width,int Height,int Left,int Top,int OriginalWidth,int OriginalHeight);
public record Step(string action,string message,int? x=null,int? y=null,string? text=null,int? x2=null,int? y2=null,int? control=null);
public interface IDesktop
{
    Task<Frame> Capture(CancellationToken token);
    Task Execute(Step step,Frame frame,CancellationToken token);
}
public interface IAIConnector
{
    Task<Step> Plan(Config config,string prompt,Frame? frame,CancellationToken token);
}
