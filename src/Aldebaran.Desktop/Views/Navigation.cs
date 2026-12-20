using Aldebaran.Desktop.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Aldebaran.Desktop.Views;

static class Navigation
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] static extern bool ShowWindowAsync(nint window,int mode);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    static readonly Dictionary<string,string> Folders=new(){
        ["downloads"]="Downloads",["documentos"]="Personal",["imagens"]="My Pictures",
        ["videos"]="My Video",["musicas"]="My Music",["area de trabalho"]="Desktop",
        ["este computador"]="MyComputerFolder",["explorador de arquivos"]="MyComputerFolder"
    };

    static async Task ShowWindow(nint handle,string action,CancellationToken token)
    {
        if(IsIconic(handle)) ShowWindowAsync(handle,9);
        await Task.Delay(120,token);
        SetForegroundWindow(handle);
        await Task.Delay(240,token);
        if(GetForegroundWindow()!=handle) throw new InvalidOperationException("O Windows não trouxe a janela para frente.");
        var r=AutomationElement.FromHandle(handle).Current.BoundingRectangle;
        if(!r.IsEmpty) await AgentPointer.Show(new System.Windows.Rect(r.Left+Math.Min(r.Width/2,160),r.Top+30,2,2),action,token);
    }

    internal static nint Foreground=>GetForegroundWindow();
    public static async Task PointToActive(CancellationToken token)
    {
        var h=GetForegroundWindow();
        if(h==0)return;
        var a=AutomationElement.FromHandle(h);
        var r=a.Current.BoundingRectangle;
        if(a.Current.ProcessId!=Environment.ProcessId && !r.IsEmpty)
            await AgentPointer.Show(new System.Windows.Rect(r.Left+Math.Min(r.Width/2,160),r.Top+30,2,2),"Aplicativo",token);
    }

    public static async Task<string?> WindowCommand(string speech,nint self,Target? previous,CancellationToken token)
    {
        string words=VoicePlanner.Clean(speech);
        var match=Regex.Match(words,@"^(?:aldebaran )?(?:por favor )?(?:pode )?(minimize|minimiza|minimizar|maximize|maximiza|maximizar|restaure|restaura|restaurar|mostre|esconda)(?: (?:o |a )?(.+?))?(?: por favor)?$");
        if(!match.Success)return null;
        var name=match.Groups[2].Value;
        var verb=match.Groups[1].Value;
        bool mine=name is "aldebaran" or "aldebaram" or "alde bara" or "painel do aldebaran" or "assistente" or "seu painel";
        if(!mine && verb is "mostre" or "esconda")return null;
        nint h=0;
        if(mine)h=self;
        else if(name is "" or "janela" or "essa janela" or "esta janela" or "janela atual" or "janela ativa"){
            h=GetForegroundWindow();
            if(h==self && previous!=null)h=previous.Handle;
        }else{
            if(name.Length<2)return "Qual janela?";
            var matches=AutomationElement.RootElement.FindAll(TreeScope.Children,Condition.TrueCondition)
                .Cast<AutomationElement>().Where(a=>a.Current.ControlType==ControlType.Window &&
                    (" "+VoicePlanner.Clean(a.Current.Name)+" ").Contains(" "+name+" ")).ToList();
            if(matches.Count!=1)return "Encontrei "+matches.Count+" janelas. Diga um título mais específico.";
            h=matches[0].Current.NativeWindowHandle;
        }
        if(h==0)return "Não encontrei uma janela ativa.";
        var window=AutomationElement.FromHandle(h);
        if(!window.TryGetCurrentPattern(WindowPattern.Pattern,out var pattern))return "A janela não oferece este controle.";
        var state=verb.StartsWith("mini")||verb=="esconda"?WindowVisualState.Minimized:
            verb.StartsWith("maxi")?WindowVisualState.Maximized:WindowVisualState.Normal;
        token.ThrowIfCancellationRequested();
        ((WindowPattern)pattern).SetWindowVisualState(state);
        if(state!=WindowVisualState.Minimized)SetForegroundWindow(h);
        await Task.Delay(180,token);
        if(((WindowPattern)pattern).Current.WindowVisualState!=state)return "A janela não confirmou a mudança.";
        return state switch{WindowVisualState.Minimized=>"Janela minimizada.",WindowVisualState.Maximized=>"Janela maximizada.",_=>"Janela restaurada."};
    }

    public static async Task<string?> Try(string speech,CancellationToken token)
    {
        var words=VoicePlanner.Clean(speech);
        var folder=Regex.Match(words,@"^(?:abra|abrir|abre|abri|va para|entre em|mostre)(?: a| o)? (?:pasta (?:de )?)?(.+)$");
        if(folder.Success && Folders.TryGetValue(folder.Groups[1].Value,out var location)){
            token.ThrowIfCancellationRequested();
            using var process=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
                UseShellExecute=false,ArgumentList={"shell:"+location}});
            await Task.Delay(850,token);
            var target=GetForegroundWindow();
            if(target!=0 && AutomationElement.FromHandle(target).Current.ClassName=="CabinetWClass")
                await ShowWindow(target,"Pasta",token);
            return "Solicitei ao Explorador a abertura de "+folder.Groups[1].Value+".";
        }
        var switchTo=Regex.Match(words,@"^(?:mude para|troque para|alterne para|volte para|selecione a janela|va para)(?: o| a)? (.+)$");
        if(switchTo.Success){
            var find=switchTo.Groups[1].Value;
            var candidates=AutomationElement.RootElement.FindAll(TreeScope.Children,Condition.TrueCondition).Cast<AutomationElement>()
                .Where(a=>a.Current.ProcessId!=Environment.ProcessId && a.Current.ControlType==ControlType.Window &&
                    (" "+VoicePlanner.Clean(a.Current.Name)+" ").Contains(" "+find+" ")).ToList();
            if(candidates.Count!=1)return "Encontrei "+candidates.Count+" janelas. Diga uma parte mais específica do título.";
            await ShowWindow(candidates[0].Current.NativeWindowHandle,"Janela",token);
            return "Janela selecionada.";
        }
        bool down=words is "role para baixo" or "rolar para baixo" or "desca a pagina";
        bool up=words is "role para cima" or "rolar para cima" or "suba a pagina";
        bool back=words is "voltar" or "volte" or "pagina anterior";
        bool next=words is "avancar" or "avance" or "proxima pagina";
        if(!down && !up && !back && !next)return null;
        var h=GetForegroundWindow();
        var root=AutomationElement.FromHandle(h);
        if(root.Current.ProcessId==Environment.ProcessId)return "Escolha outra janela por voz primeiro.";
        var pattern=down||up?AutomationElement.IsScrollPatternAvailableProperty:AutomationElement.IsInvokePatternAvailableProperty;
        var nodes=root.FindAll(TreeScope.Descendants,new PropertyCondition(pattern,true)).Cast<AutomationElement>()
            .Where(a=>!a.Current.IsOffscreen && a.Current.IsEnabled && !a.Current.BoundingRectangle.IsEmpty);
        if(down||up){
            foreach(var n in nodes.OrderByDescending(n=>n.Current.BoundingRectangle.Width*n.Current.BoundingRectangle.Height)){
                var scroll=(ScrollPattern)n.GetCurrentPattern(ScrollPattern.Pattern);
                if(!scroll.Current.VerticallyScrollable) continue;
                await AgentPointer.Show(n.Current.BoundingRectangle,down?"Descer":"Subir",token);
                token.ThrowIfCancellationRequested();
                if(GetForegroundWindow()!=h)break;
                scroll.Scroll(ScrollAmount.NoAmount,down?ScrollAmount.LargeIncrement:ScrollAmount.LargeDecrement);
                return "Rolagem solicitada.";
            }
        }else{
            var buttons=nodes.Where(n=>n.Current.ControlType==ControlType.Button &&
                (back?VoicePlanner.Clean(n.Current.Name) is "voltar" or "back":VoicePlanner.Clean(n.Current.Name) is "avancar" or "forward")).ToList();
            if(buttons.Count==1){
                var b=buttons[0];
                await AgentPointer.Show(b.Current.BoundingRectangle,back?"Voltar":"Avançar",token);
                token.ThrowIfCancellationRequested();
                if(GetForegroundWindow()==h){
                    ((InvokePattern)b.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                    return "Navegação solicitada.";
                }
            }
        }
        return "Não encontrei um controle de navegação compatível nessa janela.";
    }
}
