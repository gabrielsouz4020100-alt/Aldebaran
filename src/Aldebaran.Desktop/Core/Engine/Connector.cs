using System.Net.Http.Json;
using System.Text.Json;

namespace Aldebaran.Desktop.Core;

public class Connector(HttpClient http) : IAIConnector
{
    public string? Route {get; private set;}
    public async Task<Step> Plan(Config c,string prompt,Frame? frame,CancellationToken token)
    {
        SecuritySupervisor.Check(c);
        if(c.Provider.ChatGPT){
            Route="ChatGPT · Codex · "+c.Model;
            return await ChatGptClient.Plan(c,prompt,frame,token);
        }
        using var req=new HttpRequestMessage(HttpMethod.Post,c.Provider.Url);
        var content=new List<object>{new {type="text",text=prompt}};
        if(frame!=null)
        {
            if(!c.Screen) throw new InvalidOperationException("Captura bloqueada.");
            if(c.Provider.Claude)
                content.Add(new {type="image",source=new {type="base64", media_type="image/jpeg", data=frame.Jpeg}});
            else content.Add(new {type="image_url",image_url=new {url="data:image/jpeg;base64,"+frame.Jpeg}});
        }
        var messages=new[]{new {role="user",content}};
        if(c.Provider.Claude)
        {
            req.Headers.Add("x-api-key",c.Key);
            req.Headers.Add("anthropic-version","2023-06-01");
            req.Content=JsonContent.Create(new {model=c.Model,max_tokens=1600,messages});
        }
        else
        {
            if(c.Provider.Remote) req.Headers.Authorization=new("Bearer",c.Key);
            req.Content=JsonContent.Create(new {model=c.Model,messages});
        }
        using var res=await http.SendAsync(req,token);
        if(!res.IsSuccessStatusCode) throw new InvalidOperationException((int)res.StatusCode switch {
            401 or 403 => "Acesso recusado. Confira a chave do motor selecionado.",
            422 when c.Provider.Router && frame!=null => "Confira se há um modelo com visão habilitado na cadeia FreeLLMAPI.",
            429 => "Limite de uso atingido. Aguarde ou selecione outro modelo.",
            _ => $"HTTP {(int)res.StatusCode}. Verifique modelo, chave e suporte a imagens."
        });
        using var json=JsonDocument.Parse(await res.Content.ReadAsStringAsync(token));
        var root=json.RootElement;
        Route=res.Headers.TryGetValues("X-Routed-Via",out var routes)?routes.FirstOrDefault():
            root.TryGetProperty("model",out var used)?used.GetString():null;
        var raw=(c.Provider.Claude ? root.GetProperty("content")[0].GetProperty("text")
            : root.GetProperty("choices")[0].GetProperty("message").GetProperty("content")).GetString()?.Trim() ?? "";
        if(raw.StartsWith("```json") && raw.EndsWith("```")) raw=raw[7..^3];
        return JsonSerializer.Deserialize<Step>(raw) ?? throw new JsonException();
    }
}
