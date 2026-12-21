using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

// One instance per call. Never infer a recipient from volume or speaker identity.
public sealed class VoiceGate
{
    long confirmUntil;
    public bool SharingPaused {get;private set;}
    public bool ShareVisualRequests {get;set;}
    public bool CanShare(Config config,bool following)=>ShareVisualRequests && following && !SharingPaused && config.Provider.ChatGPT;
    public void Deny(){SharingPaused=true;}
    public void ResetChoice()=>confirmUntil=0;
    public (string? Command,string Feedback) Accept(string speech,bool requireName,long now)
    {
        var words=VoicePlanner.Clean(speech);
        bool addressed=Regex.IsMatch(words,@"^(?:oi |ei |ok )?aldebaran ");
        if(addressed){
            speech=Regex.Replace(speech,@"^\s*(?:(?:oi|ei|ok)[\s,!.]+)?aldebaran[\s,!.:]+","",RegexOptions.IgnoreCase);
            words=VoicePlanner.Clean(speech);
        }
        if(words is "cancelar" or "cancela" or "pare de ouvir" or "silenciar microfone" or "pausar microfone" or "pausar visao"){
            ResetChoice();
            return (speech,"");
        }
        if(words is "pausar compartilhamento" or "pause o compartilhamento" or "parar de compartilhar" or "pare de compartilhar"){
            Deny();ResetChoice();
            return (null,"Compartilhamento pausado. Visão local mantida.");
        }
        if(words=="aldebaran" || words.Length==0)return (null,"Diga “Aldebaran” e o pedido na mesma frase.");
        if(requireName && !addressed)return (null,"Aguardando “Aldebaran” antes do pedido.");
        if(Regex.IsMatch(words,@"^(?:(?:oi|ei|ok|hey|ola) )?(?:alexa|siri|google|gemini|claude|copilot|chat ?gpt|codex)\b")
           && !WindowIntent.ChatGptBrowser(words) && words!="chatgpt")
            return (null,"Outro assistente mencionado. Pedido ignorado.");
        if(addressed && words is "retomar compartilhamento" or "retomar compartilhamento de tela"){
            SharingPaused=false;
            return (null,"Compartilhamento retomado conforme a opção do painel.");
        }
        // Discard isolated recognition artifacts only. Never edit a longer command or dictation.
        if(!addressed && Regex.IsMatch(words,@"^(?:(?:it s|i m|we re|it makes|i spent|yeah|thank you|thanks|also|you re)(?: [a-z]+){0,4}|tritano david|its|simple|uh huh|you|okay)$")){
            ResetChoice();
            return (null,"Trecho sem comando. Repita o verbo e o alvo.");
        }
        bool pending=confirmUntil>now;
        ResetChoice();
        if(words is "confirmar brave" or "confirmar breve" or "confirmar brive"){
            return pending?("abra brave","Brave confirmado."):(null,"Nenhuma escolha pendente. Repita o pedido.");
        }
        if(pending && words is "sim" or "nao")return (null,"Escolha descartada. Diga “abra o Brave” para abrir.");
        if(Regex.IsMatch(words,@"^(?:ta |ok )?(?:(?:abra|abre|abrir|abro|abriu) (?:o )?(?:navegador )?(?:brand|brando|brava)|(?:adre lo|abriu) (?:o )?(?:brave|breve|brev))$")){
            confirmUntil=now+10000;
            return (null,"Quis dizer Brave? Diga “confirmar Brave” em até 10 segundos ou “cancelar”.");
        }
        if(Regex.IsMatch(words,@"^(?:ta )?(?:abre|abra|abrir) (?:o )?(?:navegador )?(?:brev|breve|brive|bravi|brief)$"))
            return ("abra brave","Entendi o aplicativo Brave.");
        if(Regex.IsMatch(words,@"^(?:flick|fique|click|cliquei) (?:no|na|em) (?:campo|botao|link|menu)\b"))
            return (null,"Não confirmei o verbo. Diga “clique” e o nome do controle.");
        if(BrowserTab.ShowNumbers(words) || BrowserTab.Number(words)!=null)return (speech,"");
        if(!addressed && VoicePlanner.Visual(speech) && !Regex.IsMatch(words,
            @"\b(tela|janela|visor|botao|aba|icone|pagina|print|imagem|interface|campo|menu|visivel|ve|vejo|enxerga|leia|resuma|selecione|pressione|toque|clique|clica|clicar|aperte|digite|digita|digitar|escreva|escreve|preencha|preenche|tecle|marque|destaque|circule|aponte|arraste|desenhe|abra|abre|abrir|role|calcule|mude|troque|volte|aberto|aberta|minimize|maximize|restaure|cancela|cancele|cancelar|agora|isso vezes)\b")
            && !Conversation.Interrupt(words) && Conversation.Correct(speech)==speech)
            return (null,"Se o pedido for para mim, diga “Aldebaran” antes da frase.");
        return (speech,"");
    }
}
