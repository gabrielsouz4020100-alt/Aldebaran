using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace Aldebaran.Desktop.Core;

// One producer on the UI thread; a single consumer prevents competing desktop actions.
public sealed class CallSession
{
    readonly Channel<(string Speech,long At)> queue=Channel.CreateBounded<(string,long)>(3);
    CancellationTokenSource? current;
    public long QueueMs {get;private set;}
    public bool Executing=>current!=null;
    public int Waiting=>queue.Reader.Count;
    public event Action<string>? Queued,Discarded;
    public bool Offer(string text){
        if(!queue.Writer.TryWrite((text,Environment.TickCount64)))return false;
        Queued?.Invoke(text);
        return true;
    }
    void Drain(){
        while(queue.Reader.TryRead(out var waiting))Discarded?.Invoke(waiting.Speech);
    }
    public void Interrupt()
    {
        Drain();
        current?.Cancel();
    }
    public void Complete(){Interrupt();queue.Writer.TryComplete();}

    public async Task Consume(Func<string,CancellationToken,Task> run,Action<string> report,CancellationToken session)
    {
        await foreach(var item in queue.Reader.ReadAllAsync(session)){
            session.ThrowIfCancellationRequested();
            QueueMs=Environment.TickCount64-item.At;
            if(QueueMs>15000){Discarded?.Invoke(item.Speech);report("Pedido antigo descartado. Repita se ainda precisar.");continue;}
            using var turn=CancellationTokenSource.CreateLinkedTokenSource(session);
            current=turn;
            try{await run(item.Speech,turn.Token);}
            catch(OperationCanceledException) when(!session.IsCancellationRequested){report("Ação interrompida. Continuo ouvindo.");}
            catch(OperationCanceledException){throw;}
            catch(Exception error){
                Drain();
                report(error is InvalidDataException or InvalidOperationException?error.Message:
                    "A ação falhou. Continuo ouvindo.");
            }finally{current=null;}
        }
    }
}

public sealed class Conversation(string? defaultBrowser=null)
{
    public string? LastResult {get;private set;}
    string? lastApp;
    string? lastRequest;
    bool awaitingBrowser;
    long appListUntil;
    readonly Dictionary<string,string> shortcuts=new();
    public bool TryTeach(string speech,IEnumerable<string> installed,out string reply)
    {
        reply="";
        var words=VoicePlanner.Clean(speech);
        if(words=="listar atalhos de voz"){
            reply=shortcuts.Count==0?"Nenhum atalho nesta chamada.":string.Join(" · ",shortcuts.Select(p=>$"{p.Key} → {p.Value}"));
            return true;
        }
        if(words=="esquecer atalhos de voz"){
            shortcuts.Clear();
            reply="Atalhos desta chamada removidos.";
            return true;
        }
        if(!words.StartsWith("quando eu disser ") && !words.StartsWith("quando eu falar "))return false;
        var match=Regex.Match(words,@"^quando eu (?:disser|falar) (?:abrir |abre |abra )?([a-z ]{3,24}?) (?:abra|abre|abrir) (?:o |a )?([a-z ]{2,40})$");
        string alias=match.Groups[1].Value;
        string? target=AppCommands.Exact(match.Groups[2].Value);
        var names=installed.Select(VoicePlanner.Clean).ToArray();
        if(!match.Success || target==null || names.Count(n=>n==target)!=1 || names.Contains(alias) ||
           AppCommands.Match("abra "+alias)!=null || Regex.IsMatch(alias,@"\b(nao|cancele|pare|cancelar|parar|sem|nunca|abra|abrir|feche|apague|digite|e|ou|ele|ela|isso|navegador|downloads|documentos)\b")){
            reply="Escolha outro apelido e um aplicativo conhecido. Exemplo: quando eu disser contas, abra a calculadora.";
            return true;
        }
        shortcuts[alias]=target;
        reply=$"Nesta chamada, “abrir {alias}” abre {target}.";
        return true;
    }
    public string Context {get;private set;}="";
    static readonly string[] Units="zero um dois tres quatro cinco seis sete oito nove dez onze doze treze quatorze quinze dezesseis dezessete dezoito dezenove".Split(' ');
    static readonly string[] Tens="_ _ vinte trinta quarenta cinquenta sessenta setenta oitenta noventa".Split(' ');
    internal static string? Digits(string text)
    {
        if(Regex.IsMatch(text,@"^\d{1,12}$"))return text;
        var n=Array.IndexOf(Units,text);
        if(n>=0)return n.ToString();
        var parts=text.Split(" e ");
        var ten=Array.IndexOf(Tens,parts[0]);
        if(ten<2 || parts.Length>2)return null;
        var one=parts.Length==1?0:Array.IndexOf(Units,parts[1]);
        return one is >=0 and <=9?(ten*10+one).ToString():null;
    }
    public static string ControlWords(string words)=>Regex.Replace(words,@"^(?:(?:aldebaran|por favor|ok) )+|(?: (?:por favor|aldebaran))+$","");
    public static bool Interrupt(string words)=>ControlWords(words) is "pare" or "parar" or "cancela" or "cancelar" or
        "cancele" or "cancele isso" or "para tudo" or "pare tudo" or "cancelar acao" or "nao era isso" or "para ai" or "pode cancelar" or "cancela isso" or "cancela tudo";
    public static string Correct(string text)=>Regex.Replace(text.Trim(),
        @"^(?:(?:não|nao)[, ]+)?(?:na verdade|corrigindo|quis dizer|eu quis dizer|em vez disso|melhor dizendo|troca por)\b[\s,.:]*",
        "",RegexOptions.IgnoreCase);
    // Scope a request to an explicitly named destination without sending other window titles to a model.
    static string[]? Destination(string speech)
    {
        const string action=@"(?:clique|clica|selecione|marque|aponte|digite|escreva|preencha|procure|pesquise|busque|leia|resuma|encontre|localize|mostre|role|abra|verifique)";
        var match=Regex.Match(speech.Trim(),@"^(?:na|no)\s+(?:(aba|guia|janela)\s+(?:(?:da|do|de)\s+)?)?([^,;]{2,65}?)[,\s]+("+action+@"\b.+)$",RegexOptions.IgnoreCase);
        if(!match.Success)return null;
        string name=VoicePlanner.Clean(match.Groups[2].Value);
        string rest=match.Groups[3].Value;
        if(Regex.IsMatch(name,@"\b(ou|e|sem|depois|exceto|menos)\b"))return null;
        return match.Groups[1].Value.ToLowerInvariant() switch{
            "aba" or "guia" => ["mude para a aba "+name,rest],
            "janela" => ["mude para a janela "+name,rest],
            _ when WindowIntent.ProcessFor(name)!=null => ["abra "+(AppCommands.Exact(name)??name),rest],
            _ => null
        };
    }

    public static string[] Split(string speech)
    {
        var words=VoicePlanner.Clean(speech);
        if(Regex.IsMatch(words,@"\b(nao|nunca|evite|sem abrir|cancele|cancelar)\b"))return [speech];
        if(Destination(speech) is {} scoped)return scoped;
        if(Regex.IsMatch(words,@"\b(digite|digita|escreva|escreve|preencha|preenche)\b")){
            var m=Regex.Match(speech.Trim(),@"^(.+?)\s+e\s+(?:depois\s+)?((?:digite|digita|escreva|escreve|preencha|preenche)\s+.+)$",RegexOptions.IgnoreCase);
            if(m.Success){
                var first=m.Groups[1].Value;
                if(BrowserTab.Request(first)!=null || WindowIntent.Request(first)!=null || AppCommands.Match(VoicePlanner.Clean(first))!=null)
                    return [first,m.Groups[2].Value];
            }
            return [speech];
        }
        var steps=Regex.Split(speech.Trim(),@"\s+(?:(?:e\s+)?(?:depois|então|em seguida)[,:]?\s+|e\s+(?=(?:minimize|minimiza|maximize|maximiza|restaure|abra|abre|mostre|role|volte|mude|troque|va|vá|leia|resuma|clique|clica|pesquise|pesquisa|busque|procure|calcule|multiplique|divida)\b))",RegexOptions.IgnoreCase)
            .Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
        if(steps.Length is 0 or >4)throw new InvalidDataException("Peça até quatro ações de cada vez.");
        // CalculatorAction opens its own protected window.
        if(steps.Length==2 && Regex.IsMatch(VoicePlanner.Clean(steps[0]),@"^(?:abra|abre|abrir) (?:a )?calculadora$")){
            var calculation=new Conversation().Resolve(steps[1]);
            if(VoicePlanner.Arithmetic(calculation)!=null)return [calculation];
        }
        return steps;
    }

    public string Resolve(string speech)
    {
        string words=VoicePlanner.Clean(speech);
        bool choosingApp=Environment.TickCount64<appListUntil;
        appListUntil=0;
        if(Regex.IsMatch(words,@"\b(nao|nunca|evite|cancele|exceto|sem abrir)\b"))
            return speech;
        if(Regex.IsMatch(words,@"\b(digite|digita|escreva|escreve|preencha|preenche)\b"))return speech;
        var q=Regex.Replace(words,@"^(?:aldebaran |agora |e agora |por favor |voce |sera que |consegue |conseguiria |teria como |faz o favor de |pode |poderia |da pra |tem como |eu |gostaria que |queria que |quero que |preciso que |me )+","");
        q=Regex.Replace(q,@"(?: (?:pra mim|para mim|por favor|por gentileza))+$","");
        // Only strip conversational fillers before a complete opening request.
        q=Regex.Replace(q,@"^(?:(?:ta |tudo bem |agora |abora |vamos fazer o seguinte |bora fazer o seguinte |faz o seguinte |entao |beleza |bom )+)(?=(?:abra|abre|abro|abrir) )","");
        if(Regex.IsMatch(q,@"^(?:abra|abre|abrir) (?:o |a )?(?:menu|link|botao|campo|item|opcao|icone)\b"))
            return "clique no "+Regex.Replace(q,@"^(?:abra|abre|abrir) (?:o |a )?","");
        if(BrowserTab.Relative(q)!=null)return q;
        if(BrowserTab.Search(speech)!=null)return speech;
        if(WindowIntent.ChatGptBrowser(q))return "mude para chatgpt brave";
        if(choosingApp && AppCommands.Exact(q) is string chosen)return "abra "+chosen;
        if(q=="brave")return "mude para brave";
        if(BrowserTab.Request(q)!=null || LocalButton.Parse(q)!=null)return q;
        var learned=Regex.Match(q,@"^(?:abra|abre|abrir|inicie) (?:a |o )?(.+)$");
        if(learned.Success && shortcuts.TryGetValue(learned.Groups[1].Value,out var known))return "abra "+known;
        if(AppCommands.Match(q) is string shortcut)return "abra "+shortcut;
        if(Regex.IsMatch(q,@"^(?:abra|abre|abro|abrir|inicie) (?:o |a )?(?:chat ?g ?p ?t|chat pt|chat gepete|chat gpt desktop)$"))
            return "abra chatgpt";
        if(Regex.IsMatch(q,@"^(?:abra|abre|abro|abrir) (?:um |o )?(?:browser|navegador) (?:brave|chrome|firefox|edge)$"))
            q="abra "+q.Split(' ')[^1];
        if(q is "quero anotar uma coisa" or "preciso anotar algo" or "quero fazer uma anotacao" or "preciso fazer uma anotacao")
            return "abra bloco de notas";
        if(awaitingBrowser){
            awaitingBrowser=false;
            var browser=Regex.Replace(q,@"^(?:o |um |pode ser o )","");
            if(AppCommands.Exact(browser)=="brave")return "abra brave";
            if(browser is "brave" or "firefox" or "chrome" or "google chrome" or "edge" or "microsoft edge")
                return "abra "+(browser=="chrome"?"google chrome":browser=="edge"?"microsoft edge":browser);
        }
        if(Regex.IsMatch(q,@"^(quero|queria|preciso|gostaria de) (fazer|resolver) (uma conta|um calculo)$"))
            return "abra calculadora";
        if(!Regex.IsMatch(speech,@"[-+*/.,]\d")){
            var math=Regex.Match(q,@"^(?:(?:calcule|calcula|quanto que da|quanto que e|quanto da|quanto e|calcular|multiplique|quanto seria|faca a conta|divida) )?(.+?) (mais|menos|vezes|dividido por|por) (.+)$");
            if(math.Success && Digits(math.Groups[1].Value) is string a && Digits(math.Groups[3].Value) is string b){
                var op=math.Groups[2].Value;
                if(op!="por" || q.StartsWith("multiplique ") || q.StartsWith("divida "))
                    return a+(op=="mais"?"+":op=="menos"?"-":op=="vezes"||q.StartsWith("multiplique ")?"*":"/")+b;
            }
        }
        if(q is "de novo" or "repita" or "repete" && lastRequest!=null &&
            Regex.IsMatch(lastRequest,@"^(role |volte$|avance$)"))return lastRequest;
        var app=Regex.Match(q,@"^(?:abrisse|abra|abre|abrir|abrindo|abri|iniciar|inicia|inicie|quero usar|quero abrir|preciso abrir|preciso usar|gostaria de abrir|quero ver|preciso ver|estou precisando do|preciso do|preciso da|preciso de|me leve para|leve para|ir para) (?:a |o |um |uma )?(.+)$");
        if(app.Success && !Regex.IsMatch(q,@"\b(mais|vezes|menos|divid\w*|multipli\w*|calcule|some|conta|tela|janela|visor|aqui|isso|botao)\b|\d")){
            var target=Regex.Replace(app.Groups[1].Value,@"^(?:(?:pra|para) mim (?:a |o )?)?(?:meus |minhas |meu |minha )?","");
            if(target.Length==0)return speech;
            if(target is "chrome" or "google chrome")target="google chrome";
            if(target=="edge")target="microsoft edge";
            if(target is "ele" or "ela" or "isso") return lastApp==null?speech:"abra "+lastApp;
            if(target is "navegador" or "browser"){
                if(defaultBrowser is "brave" or "google chrome" or "microsoft edge" or "firefox")
                    return "abra "+defaultBrowser;
                awaitingBrowser=true;
                throw new InvalidDataException("Qual navegador você quer abrir?");
            }
            return "abra "+target;
        }
        var window=Regex.Match(q,@"^(minimizar|minimize|minimiza|minimizasse|maximizar|maximize|maximiza|maximizasse|restaure|restaurar|restaura|restaurasse|esconda)(?: (.+))?$");
        if(window.Success){
            var verb=window.Groups[1].Value;
            string target=window.Groups[2].Value;
            if(target is "chrome" or "google chrome")target="google chrome";
            if(target=="edge")target="microsoft edge";
            if(target is "ele" or "ela" or "o mesmo" or "a mesma" or "isso")target=lastApp??"janela ativa";
            if(target is "voce" or "seu painel" or "o seu painel")target="aldebaran";
            return (verb.StartsWith("max")?"maximize ":verb.StartsWith("rest")?"restaure ":"minimize ")+target;
        }
        if(Regex.IsMatch(q,@"^(?:desca|desce|role|rola|rolar|descer)(?: a pagina)?(?: um pouco| mais)?(?: para baixo| pra baixo| para baixo um pouco)?$") || q=="va para baixo")
            return "role para baixo";
        if(Regex.IsMatch(q,@"^(?:suba|sobe|role|rola|rolar|subir|va)(?: a pagina)?(?: um pouco| mais)?(?: para cima| pra cima)$") || q is "sobe um pouco" or "suba um pouco" or "suba")
            return "role para cima";
        if(q is "vai pra baixo" or "desce mais um pouco" or "mais pra baixo")return "role para baixo";
        if(q is "vai pra cima" or "sobe mais um pouco" or "mais pra cima")return "role para cima";
        if(q is "voltar" or "volte" or "volta" or "volte uma pagina")return "volte";
        if(q is "avancar" or "avance" or "avanca")return "avance";
        if(LastResult!=null){
            var arithmetic=Regex.Match(q,@"^(?:e |agora )*(multiplica|multiplique|vezes|divida|divide|dividido|mais|menos|soma|some|subtraia)(?: isso| esse resultado| o resultado| esse valor)?(?: por| com)? (.+)$");
            if(arithmetic.Success && Digits(arithmetic.Groups[2].Value) is string operand && !Regex.IsMatch(speech,@"[-+*/.,]\d")){
                var op=arithmetic.Groups[1].Value;
                var operation=op.StartsWith("div")?"/":op.StartsWith("mult")||op=="vezes"?"*":op.StartsWith("so")||op=="mais"?"+":"-";
                return LastResult+operation+operand;
            }
        }
        if(WindowIntent.Request(q)!=null)return q;
        if(Regex.IsMatch(q,@"^(?:mude para|troque para|alterne para|volte para|va para|mostre a pasta|mostre o aldebaran)\b"))return q;
        return speech;
    }

    public void Remember(string request,string response)
    {
        if(VoicePlanner.Clean(request) is "listar aplicativos" or "liste os aplicativos" or "quais aplicativos estao instalados")
            appListUntil=Environment.TickCount64+20000;
        var app=VoicePlanner.AppRequest(request);
        if(app!=null && (response.StartsWith("Solicitei") || response.StartsWith("Retomei") || response.StartsWith("Abri ")))lastApp=app;
        var result=Regex.Match(response,@"^\d+[-+*/]\d+ = (\d{1,12})$");
        if(result.Success){LastResult=result.Groups[1].Value;lastApp="calculadora";}
        else if(Regex.IsMatch(response,@"^\d+[-+*/]\d+ = "))LastResult=null;
        if(response.StartsWith("Janela selecionada") && WindowIntent.Request(request) is string selected)lastApp=selected;
        if(response.StartsWith("Janela ") && Regex.IsMatch(request,@"^(minimize|maximize|restaure) "))
            lastApp=Regex.Replace(request,@"^\w+ (?:o |a )?","");
        lastRequest=request;
        Context="Aplicativo anterior: "+(lastApp??"desconhecido")+". Último resultado aritmético: "+(LastResult??"nenhum");
        if(response.EndsWith('?') && !VoicePlanner.Visual(request))
            Context+=$". Esclarecimento pendente: {request[..Math.Min(150,request.Length)]} / {response[..Math.Min(160,response.Length)]}";
    }
}
