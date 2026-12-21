namespace Aldebaran.Desktop.Core;

public static class SecuritySupervisor
{
    public static bool NavigationLink(string label,string? href)
    {
        if(label.Length<2 || !Uri.TryCreate(href,UriKind.Absolute,out var uri) ||
           uri.Scheme!="https" || uri.UserInfo.Length!=0 || !uri.IsDefaultPort)return false;
        var words=VoicePlanner.Clean(label+" "+Uri.UnescapeDataString(uri.PathAndQuery+" "+uri.Fragment));
        return !System.Text.RegularExpressions.Regex.IsMatch(words,
            @"\b(compr\w*|buy|checkout|cart|carrinho|pag\w*|pay\w*|order|pedido|assinar|subscribe|cancel\w*|contrat\w*|adicion\w*|add|enviar|envie|send|compartilh\w*|share|publicar|post|exclu\w*|delet\w*|remov\w*|apag\w*|salvar|save|alterar|editar|edit|confirm\w*|aceit\w*|accept|aprovar|approve|autorizar|authorize|oauth|login|logout|entrar|sair|senha|password|token|download|baixar|instalar|install|unsubscribe|transfer\w*|consent|allow|permitir|reset|execute|executar|resgatar|ativar|desativar)\b");
    }

    public static bool NavigationButton(string label)=>VoicePlanner.Clean(label) is
        "voltar" or "avancar" or "proximo" or "proxima" or "anterior" or "inicio" or "menu" or
        "mostrar mais" or "ver mais" or "reproduzir" or "pausar" or "tela cheia" or "sair da tela cheia" or
        "next" or "previous" or "back" or "forward" or "home" or "play" or "pause" or "full screen";

    public static bool Arrived(Uri destination,string address)
    {
        address=address.Trim();
        if(!address.Contains("://"))address="https://"+address;
        if(!Uri.TryCreate(address,UriKind.Absolute,out var actual) || actual.UserInfo.Length!=0)return false;
        static string Host(Uri u)=>u.IdnHost.StartsWith("www.")?u.IdnHost[4..]:u.IdnHost;
        return actual.Scheme==destination.Scheme && actual.Port==destination.Port && Host(actual)==Host(destination)
            && actual.AbsolutePath.TrimEnd('/')==destination.AbsolutePath.TrimEnd('/') &&
            actual.Query==destination.Query && actual.Fragment==destination.Fragment;
    }

    public static void Check(Config c)
    {
        if (!Provider.All.Contains(c.Provider) || string.IsNullOrWhiteSpace(c.Model))
            throw new InvalidOperationException("Informe o ID do modelo.");
        if (c.Provider.Remote && !c.External)
            throw new InvalidOperationException("Autorize o envio externo para este motor.");
        if (c.Provider.Remote && !c.Provider.ChatGPT && string.IsNullOrWhiteSpace(c.Key))
            throw new InvalidOperationException("Informe a chave deste motor.");
    }
    public static void Validate(Config c, Step s, Frame? f)
    {
        Check(c);
        if (string.IsNullOrWhiteSpace(s.message)) throw new InvalidDataException("Resposta sem explicação.");
        if (s.action=="answer") return;
        if (c.Screen && f!=null && (s.action switch {
            "detail" => true,
            "key" => c.Keyboard && s.text is "tab" or "left" or "right" or "up" or "down",
            "drag" => c.Mouse && s.x>=0 && s.y>=0 && s.x<f.Width && s.y<f.Height &&
                s.x2>=0 && s.y2>=0 && s.x2<f.Width && s.y2<f.Height && (s.x!=s.x2 || s.y!=s.y2),
            "mark" => s.x>=0 && s.x<f.Width && s.y>=0 && s.y<f.Height,
            "scroll" => c.Mouse && s.text is "up" or "down",
            "click" => c.Mouse && s.x>=0 && s.x<f.Width && s.y>=0 && s.y<f.Height,
            "type" => c.Keyboard && s.text is { Length: >0 and <=500 }
                && !s.text.Any(ch=>char.IsControl(ch) || char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format),
            _ => false
        })) return;
        throw new InvalidDataException("Ação inválida ou sem permissão. Nada foi executado neste passo.");
    }
}
