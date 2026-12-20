using System.Text.Json;

namespace Aldebaran.Desktop.Core;

public static class ModelCatalog
{
    public static async Task<string[]> List(HttpClient http,Provider provider,string key,CancellationToken token)
    {
        if(!Provider.All.Contains(provider) || provider.ChatGPT || !provider.Remote)
            throw new InvalidOperationException("Escolha um provedor de API.");
        if(string.IsNullOrWhiteSpace(key))throw new InvalidOperationException("Informe a chave da API.");
        var endpoint=new Uri(new Uri(provider.Url),provider.Claude?"models?limit=1000":"../models");
        using var request=new HttpRequestMessage(HttpMethod.Get,endpoint);
        if(provider.Claude){
            request.Headers.Add("x-api-key",key);
            request.Headers.Add("anthropic-version","2023-06-01");
        }else request.Headers.Authorization=new("Bearer",key);
        using var response=await http.SendAsync(request,token);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException((int)response.StatusCode switch {
            401 or 403=>"Chave inválida ou sem permissão para listar modelos.",
            429=>"Limite de consultas atingido. Tente depois.",
            _=>"O provedor não retornou o catálogo. Digite o ID manualmente."
        });
        using var json=JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        return json.RootElement.GetProperty("data").EnumerateArray()
            .Select(item=>item.GetProperty("id").GetString()??"")
            .Where(id=>id.Length is >0 and <=256 && !id.Any(char.IsControl))
            .Distinct().Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
