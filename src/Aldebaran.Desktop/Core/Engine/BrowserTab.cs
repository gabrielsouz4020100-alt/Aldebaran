using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

public static class BrowserTab
{
    public static string? Request(string speech)
    {
        var words=Conversation.ControlWords(VoicePlanner.Clean(speech));
        var m=Regex.Match(words,@"^(?:(?:mude|muda|troque|troca|va|vai|volte|volta|ir) (?:para|pra)|selecione|abra|abre|abrir)(?: a)? (?:aba|guia) (?:do |da |de )?(.{2,80})$");
        if(!m.Success || Regex.IsMatch(words,@"\b(nao|sem|nunca|depois|entao|ou|e|digite|escreva)\b"))return null;
        return m.Groups[1].Value;
    }

    public static int Unique(string query,IEnumerable<string> titles)
    {
        var matches=titles.Select((t,i)=>(name:VoicePlanner.Clean(t),i))
            .Where(t=>(" "+t.name+" ").Contains(" "+query+" ")).ToList();
        return matches.Count switch {0=>-1,1=>matches[0].i,_=>-2};
    }
}
