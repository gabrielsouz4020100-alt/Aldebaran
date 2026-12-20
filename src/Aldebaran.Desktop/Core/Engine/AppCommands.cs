using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Core;

// Resolve only a complete command. The shell still checks for exactly one installed ID.
public static class AppCommands
{
    static readonly Dictionary<string,string[]> Names=new(){
        ["calculadora"]=["calculator","calculador","calculadores","calculadora do windows","calc"],
        ["bloco de notas"]=["bloco notas","notepad","bloco de nota"],
        ["chatgpt"]=["chat gpt","chat pt","chat g p t","chat gepete","chat gpt desktop"],
        ["visual studio code"]=["vs code","v s code","vscode","visual studio codigo"],
        ["explorador de arquivos"]=["explorer","file explorer","explorador","explorador de arquivo"],
        ["ferramenta de captura"]=["captura de tela","snipping tool"],
        ["microsoft edge"]=["edge","navegador edge"],
        ["brave"]=["navegador brave","brave browser","breve","brive","bravi","navegador brive","navegador breve","navegador bravi"],
        ["obsidian"]=["obsidiana"],["maestri"]=[],["claude"]=[],["gemini"]=[],
        ["slack"]=[],["opencode"]=["open code"],["openbot"]=["open bot"]
    };
    public static string? Exact(string name)
    {
        foreach(var (target,aliases) in Names)
            if(name==target || aliases.Contains(name))return target;
        return null;
    }

    static int Distance(string x,string y)
    {
        var row=Enumerable.Range(0,y.Length+1).ToArray();
        for(int i=1;i<=x.Length;i++){
            int diagonal=row[0];row[0]=i;
            for(int j=1;j<=y.Length;j++){
                int above=row[j];
                row[j]=Math.Min(Math.Min(above,row[j-1])+1,diagonal+(x[i-1]==y[j-1]?0:1));
                diagonal=above;
            }
        }
        return row[^1];
    }
    // Explicit local launch only. Never pass dictated text to the CLI.
    public static string ClaudePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local","bin","claude.exe");
    public static bool ClaudeCode(string q)=>Regex.IsMatch(q,
        @"^(?:abra|abre|abrir|abri|abram|inicie|iniciar|inicia|abrisse|quero abrir|preciso abrir|gostaria de abrir) (?:(?:pra|para) mim )?(?:o |a )?(?:app |aplicativo )?(?:(?:claude|cloud|closh) ?code|clo de cude)$");

    public static string? Match(string q)
    {
        if(ClaudeCode(q))return "claude code";
        var command=Regex.Match(q,@"^(?:abra|abre|abrir|abri|abram|inicie|iniciar|inicia|abrisse|quero abrir|preciso abrir|gostaria de abrir) (?:(?:pra|para) mim )?(?:o |a |um |uma )?(?:app |aplicativo )?([a-z ]{2,36})$");
        if(!command.Success)return null;
        string name=command.Groups[1].Value;
        if(Regex.IsMatch(name,@"\b(nao|sem|e|ou|depois|nunca|menos|mais|nem|em|para|por|com)\b"))return null;
        if(Exact(name) is string exact)return exact;
        // Never guess short names, paths or system utilities. Compare the entire name.
        if(name.Length<7)return null;
        var ranked=Names.Keys.Where(k=>k.Length>=7 && k[0]==name[0] &&
            k.Count(c=>c==' ')==name.Count(c=>c==' '))
            .Select(k=>(Name:k,Cost:Distance(k,name))).OrderBy(x=>x.Cost).Take(2).ToArray();
        if(ranked.Length==0 || ranked[0].Cost>(name.Length>=11?2:1))return null;
        if(ranked.Length==2 && ranked[1].Cost-ranked[0].Cost<2)return null;
        return ranked[0].Name;
    }
}
