using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

public static class WindowIntent
{
    public static bool Filler(string words)=>words is "mm hmm" or "mm" or "hmm" or "hum" or "uh" or "uh huh" or "aham" or "meu deus";

    public static bool ChatGptBrowser(string words)=>Regex.IsMatch(words,
        @"^(?:(?:mude|troque|va|volte) (?:para|pra|pro) (?:a |o )?(?:janela do )?)?(?:chatgpt|chat gpt|chat g p t|chat se piti) (?:no |do )?(?:brave|bravi|brive|breve)$");

    public static string? BrowserFor(string? id)=>id?.ToLowerInvariant() switch{
        "bravehtml"=>"brave","chromehtml"=>"google chrome","msedgehtm"=>"microsoft edge",
        string x when x.StartsWith("firefoxurl-")=>"firefox",_=>null
    };

    public static string? Request(string speech)
    {
        var words=Conversation.ControlWords(VoicePlanner.Clean(speech));
        var m=Regex.Match(words,@"^(?:(?:mude|muda|troque|troca|alterne|volte|volta|va|vai|ir) (?:para|pra|pro)|selecione a janela|traga para frente|foque em)(?: o| a| no| na)? (?:janela (?:do |da |de )?)?(.{2,85})$");
        if(!m.Success || Regex.IsMatch(words,@"\b(nao|sem|nunca|depois|entao|ou|e|digite|escreva|aba|guia)\b"))return null;
        return m.Groups[1].Value;
    }

    public static string? ProcessFor(string name)=>(AppCommands.Exact(name)??name) switch {
        "brave"=>"brave","obsidian"=>"obsidian","visual studio code"=>"code",
        "microsoft edge"=>"msedge","bloco de notas"=>"notepad","slack"=>"slack",
        "calculadora"=>"calculatorapp","claude"=>"claude","chatgpt"=>"chatgpt",
        "chrome" or "google chrome"=>"chrome","firefox"=>"firefox","codex"=>"codex",
        "explorador de arquivos"=>"explorer","maestri"=>"maestri","whatsapp"=>"whatsapp",
        _=>null
    };

    public static int[] Matches(string name,IEnumerable<(string Title,string Process)> windows)
    {
        var process=ProcessFor(name);
        var ranked=windows.Select((w,i)=>{
            var title=VoicePlanner.Clean(w.Title);
            if(name=="chatgpt brave"){
                bool match=w.Process.Equals("brave",StringComparison.OrdinalIgnoreCase) &&
                    (" "+title.Replace("chat gpt","chatgpt")+" ").Contains(" chatgpt ");
                return (score:match?(title=="chatgpt brave"?3:2):0,i);
            }
            int score=process!=null ? (process.Equals(w.Process,StringComparison.OrdinalIgnoreCase)?3:0)
                : title==name?2:(" "+title+" ").Contains(" "+name+" ")?1:0;
            return (score,i);
        }).Where(x=>x.score>0).ToArray();
        if(ranked.Length==0)return [];
        int best=ranked.Max(x=>x.score);
        return ranked.Where(x=>x.score==best).Select(x=>x.i).ToArray();
    }
}
