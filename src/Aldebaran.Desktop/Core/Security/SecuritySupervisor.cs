namespace Aldebaran.Desktop.Core;

public static class SecuritySupervisor
{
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
