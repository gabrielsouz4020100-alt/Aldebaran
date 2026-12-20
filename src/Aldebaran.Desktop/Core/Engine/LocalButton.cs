using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

public static class LocalButton
{
    public static (string Label,bool Click)? Parse(string speech)
    {
        var words=VoicePlanner.Clean(speech);
        var match=Regex.Match(words,@"^(?:por favor )?(?:(clique|clica|clicar|toque|pressione|aperte)(?: no| em| o| na)?|(?:aponte|mostre|localize|onde fica|onde esta)(?: para| pra)?(?: o)?) botao (.{1,65}?)(?: por favor)?$");
        if(!match.Success)match=Regex.Match(words,@"^(?:por favor )?(clique|clica|toque) em (.{2,65}?)(?: por favor)?$");
        if(!match.Success || Regex.IsMatch(words,@"\b(nao|sem|nunca|depois|entao|digite|escreva|e|ou)\b"))return null;
        return (match.Groups[2].Value,match.Groups[1].Success);
    }
}
