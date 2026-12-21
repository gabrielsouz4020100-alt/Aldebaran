using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

public static class BrowserTab
{
    public static bool Immediate(string command)
    {
        var words=VoicePlanner.Clean(command);
        return ShowNumbers(words) || Number(words)!=null || Relative(words)!=null || Request(words)!=null ||
            ClickTitle(words)!=null || LocalButton.ChatRequest(command)!=null ||
            AppCommands.Match(words)=="brave" || words is "brave" or "volte" or "avance" or "role para baixo" or "role para cima";
    }

    public static bool ShowNumbers(string words)=>Regex.IsMatch(words,
        @"^(?:mostre|mostrar|mostra|exiba|exibir|marque|numerar|numere) (?:(?:os|as|todos os) )?(?:numeros|links|botoes|opcoes|controles|itens|alvos)(?: da tela| na tela| da pagina)?$");
    public static int? Number(string words)
    {
        var m=Regex.Match(words,@"^(?:(?:clique|clica|clicar|toque|selecione|escolha|abra|abre) (?:(?:no|na|em|o|a) )?(?:numero |item |opcao |link )?|numero )(.{1,22})$");
        var value=m.Groups[1].Value switch{"uma"=>"um","duas"=>"dois","meia"=>"seis",var s=>s};
        return m.Success && int.TryParse(Conversation.Digits(value),out var n) && n is >0 and <=60?n:null;
    }

    public static string? Request(string speech)
    {
        var words=Conversation.ControlWords(VoicePlanner.Clean(speech));
        var m=Regex.Match(words,@"^(?:(?:mude|muda|troque|troca|va|vai|volte|volta|ir) (?:para|pra)|selecione|abra|abre|abrir|(?:clique|clica|clicar|toque) (?:na|em))(?: a)? (?:aba|guia) (?:do |da |de )?(.{2,80})$");
        if(!m.Success || Regex.IsMatch(words,@"\b(nao|sem|nunca|depois|entao|ou|e|digite|escreva)\b"))return null;
        return NormalizeTitle(m.Groups[1].Value);
    }

    // Whole labels only. Never rewrite dictation, searches or arbitrary dialogue.
    public static string NormalizeTitle(string label)=>label switch {
        "whats app" or "whatsapp" or "whatsap" or "vhatsap" or "vnatsep" or "vhatzep" or "uatsap"=>"whatsapp",
        "whats app web"=>"whatsapp web",
        _=>label
    };

    public static string? ClickTitle(string speech)
    {
        var words=Conversation.ControlWords(VoicePlanner.Clean(speech));
        var match=Regex.Match(words,@"^(?:clique|clica|clicar|toque) (?:no|na|em) (.{2,40})$");
        if(!match.Success)return null;
        var label=NormalizeTitle(match.Groups[1].Value);
        return label is "whatsapp" or "whatsapp web" or "youtube" or "github" or "gmail" or "chatgpt"?label:null;
    }

    public static string? Relative(string speech)
    {
        var words=Conversation.ControlWords(VoicePlanner.Clean(speech));
        if(Regex.IsMatch(words,@"^(?:troque|troca|trocar|muda|mude|mudar|alterne|alterna|pule|pula) (?:de |a )?(?:aba|guia)$"))return "next";
        if(Regex.IsMatch(words,@"^(?:volte|volta|voltar) (?:uma |1 )(?:aba|guia)$"))return "previous";
        if(Regex.IsMatch(words,@"^(?:clique|clica|clicar|toque) (?:no |na |em )?(?:(?:botao|bota) )?(?:nova (?:guia|aba)|(?:guia|aba) nova)$"))return "new";
        var m=Regex.Match(words,@"^(?:(?:(?:mude|muda|troque|troca|va|vai|volte|volta|ir|passe|passa|pule|avance) (?:para|pra)|(?:clique|clica|toque) (?:na|em)) (?:a )?|abra |abre |abrir |crie |criar )?(?:uma |a )?(?:(proxima|anterior|nova|seguinte) (?:aba|guia)|(?:aba|guia) (proxima|anterior|nova|seguinte))$");
        if(!m.Success)return null;
        return (m.Groups[1].Value+m.Groups[2].Value) switch{"anterior"=>"previous","nova"=>"new",_=>"next"};
    }

    public static string? Search(string speech)
    {
        var m=Regex.Match(speech.Trim(),@"^(?:por favor[ ,]+)?(?:pesquisa|pesquisar|pesquise|busque|busca|buscar|procure)(?: (?:no|na) (?:meu )?(?:navegador|internet|google|web))?(?: por| sobre)? (.+?)(?: (?:no|na) (?:meu )?(?:navegador|internet|google|web))?[.!]?$",RegexOptions.IgnoreCase);
        string q=m.Groups[1].Value.Trim();
        if(q.Length is <2 or >200 || q.Any(char.IsControl) ||
            Regex.IsMatch(VoicePlanner.Clean(q),@"\b(nao|nunca|senha|token|chave privada|cartao|cpf|nesta pagina|nesse site|neste site|na tela|na pagina|no computador|nos arquivos|na pasta|em meus arquivos|aqui|no youtube|no brave|no chrome|no edge|depois|em seguida)\b"))return null;
        return q;
    }

    public static int Unique(string query,IEnumerable<string> titles)
    {
        query=VoicePlanner.Clean(query);
        if(query.Length==0)return -1;
        var matches=titles.Select((t,i)=>(name:VoicePlanner.Clean(t),i))
            .Where(t=>(" "+t.name+" ").Contains(" "+query+" ")).ToList();
        return matches.Count switch {0=>-1,1=>matches[0].i,_=>-2};
    }
}
