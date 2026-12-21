using Aldebaran.Desktop.Core;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Views;

static partial class Navigation
{
    internal static List<(string Id,string Name)> IndexApps()
    {
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        dynamic folder=shell.NameSpace("shell:AppsFolder");
        var matches=new List<(string Id,string Name)>();
        foreach(dynamic item in folder.Items()){
            string title=item.Name;
            if(string.IsNullOrWhiteSpace(title))continue;
            var requested=VoicePlanner.Clean(title);
            string id=item.Path;
            if(Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9._-]*(?:![a-zA-Z0-9._-]+)?\z") &&
                !Regex.IsMatch(requested,@"\b(terminal|powershell|prompt|instalador|configuracoes|desinstalar|uninstall|cmd|console|script|administrador|remover|setup|install|regedit|executar)\b"))
                matches.Add((id,title));
        }
        return matches;
    }
    internal static async Task<string> OpenInstalled(string name,Task<List<(string Id,string Name)>> installed,CancellationToken token)
    {
        var requested=VoicePlanner.Clean(name);
        var apps=await installed.WaitAsync(token);
        var matches=apps.Where(a=>VoicePlanner.Clean(a.Name)==requested).ToList();
        if(matches.Count!=1){
            var options=apps.Where(a=>VoicePlanner.Clean(a.Name).Contains(requested)).Select(a=>a.Name).Distinct().Take(3).ToArray();
            throw new InvalidOperationException(options.Length==0?"Não reconheci esse aplicativo. Repita o nome ou diga ‘listar aplicativos’.":"Qual você quis dizer? "+string.Join(", ",options));
        }
        var entry=matches[0];
        token.ThrowIfCancellationRequested();
        var original=Foreground;
        var before=WindowDesktop.List().Select(w=>w.Handle).ToHashSet();
        using var launch=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
            UseShellExecute=false,ArgumentList={@"shell:AppsFolder\"+entry.Id}});
        var process=WindowIntent.ProcessFor(requested);
        for(int i=0;i<50;i++){
            await Task.Delay(100,token);
            var visible=WindowDesktop.List();
            var candidates=visible.Where(w=>process!=null?ProcessName(w)==process:
                !before.Contains(w.Handle) && (ProcessName(w)==requested || (" "+VoicePlanner.Clean(w.Title)+" ").Contains(" "+requested+" "))).ToList();
            if(candidates.Count==0)continue;
            var match=candidates.FirstOrDefault(w=>w.Handle==Foreground);
            if(match==null && candidates.Count==1 && !before.Contains(candidates[0].Handle) && i>=8){
                if(Foreground!=original)continue;
                await Focus(candidates[0],token);
                match=candidates[0];
            }
            if(match!=null && match.Handle==Foreground && !IsIconic(match.Handle))return "Abri "+entry.Name+".";
        }
        return "Pausada · pedi para abrir "+entry.Name+", mas não confirmei o foco.";
    }

}
