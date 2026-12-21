using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

public static class LocalButton
{
    public static (string Label,string Text)? Fill(string speech)
    {
        var match=Regex.Match(speech.Trim(),@"^(?:por favor[ ,]+)?(?:preencha|preenche|preencher)\s+(?:o\s+)?campo\s+(.{1,65}?)\s+com\s+(.{1,500})$",RegexOptions.IgnoreCase);
        if(!match.Success || speech.Any(ch=>char.IsControl(ch) || char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format))return null;
        var label=VoicePlanner.Clean(match.Groups[1].Value);
        var text=match.Groups[2].Value.Trim();
        if(label.Length==0 || text.Length==0 || Regex.IsMatch(VoicePlanner.Clean(speech),
            @"\b(nao|nunca|depois|senha|password|cartao|token|codigo de seguranca|chave privada|meu nome|minha|envie|enviar|pressione|clique|clica)\b"))return null;
        return (label,text);
    }

    // Only propose an alternative spelling for an explicit selection. It still needs approval.
    public static string? AlternateLink(string speech,string label)
    {
        if(!Regex.IsMatch(VoicePlanner.Clean(speech),@"^(selecione|seleciona|selecionar|escolha|escolhe) ") ||
            !Regex.IsMatch(label,@"^[a-z]{5,}[mn]$"))return null;
        return label[..^1]+(label[^1]=='n'?"m":"n");
    }

    public static (string Label,bool Click)? Parse(string speech)
    {
        var words=VoicePlanner.Clean(speech);
        var match=Regex.Match(words,@"^(?:por favor )?(?:(clique|clica|clicar|toque|pressione|aperte)(?: no| em| o| na)?|(?:aponte|mostre|localize|onde fica|onde esta)(?: para| pra)?(?: o)?) botao (.{1,65}?)(?: por favor)?$");
        if(!match.Success)match=Regex.Match(words,@"^(?:por favor )?(clique|clica|clicar|toque|pressione|aperte) (?:em|no|na|sobre) (?:(?:link|campo|menu|opcao|item|icone|anime|serie|filme|video|titulo|cartaz|capa) )?(.{2,65}?)(?: por favor)?$");
        if(!match.Success)match=Regex.Match(words,@"^(?:por favor )?(selecione|seleciona|selecionar|escolha|escolhe|clique|clica) (?:(?:no|na|em|o|a) )?(?:(?:anime|serie|filme|video|link|item|titulo|opcao|cartaz|capa|botao) )?(.{2,65}?)(?: por favor)?$");
        if(match.Success && Regex.IsMatch(words,@"^(selecione|seleciona|selecionar|escolha|escolhe) ") && Regex.IsMatch(match.Groups[2].Value,@"^(?:tudo|todos|todas|aqui|ali|isso|algo|um|uma|qualquer|no|na|em|o|a|aba|guia|janela|texto|arquivo|campo)(?: |$)"))return null;
        if(!match.Success || Regex.IsMatch(words,@"\b(nao|sem|nunca|depois|entao|digite|escreva|e|ou)\b"))return null;
        return (match.Groups[2].Value,match.Groups[1].Success);
    }
}
