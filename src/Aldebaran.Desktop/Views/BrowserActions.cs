using System.Runtime.InteropServices;
using System.Windows.Automation;
using Aldebaran.Desktop.Core;

namespace Aldebaran.Desktop.Views;

static partial class Navigation
{
    public static bool Browser(Target w)=>ProcessName(w) is "brave" or "chrome" or "msedge" or "firefox";

    public static Target? CurrentBrowser(Target? previous)
    {
        var active=Foreground;
        var windows=WindowDesktop.List().Where(Browser).ToList();
        return windows.FirstOrDefault(w=>w.Handle==active)
            ?? windows.FirstOrDefault(w=>w.Handle==previous?.Handle && w.Pid==previous.Pid)
            ?? windows.FirstOrDefault(w=>!IsIconic(w.Handle)) ?? windows.FirstOrDefault();
    }

    static void CheckBrowser(Target browser,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        GetWindowThreadProcessId(browser.Handle,out int pid);
        if(pid!=browser.Pid || Foreground!=browser.Handle || !Browser(browser) || IsIconic(browser.Handle))
            throw new InvalidOperationException("O navegador perdeu o foco.");
    }

    // Only two native shortcuts. Never turn a transcript into keystrokes or a shell argument.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct KeyInput {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32")] static extern uint SendInput(uint count,KeyInput[] input,int size);
    static void BrowserKey(Target browser,bool newTab,CancellationToken token)
    {
        foreach(var k in new[]{1,2,13,16,17,18,27,84,91,92})
            if(WindowDesktop.GetAsyncKeyState(k)<0)throw new InvalidOperationException("Teclado ou mouse em uso.");
        KeyInput K(ushort code,bool up=false)=>new(){type=1,key=code,flags=up?2u:0u};
        KeyInput[] input=newTab?[K(17),K(84),K(84,true),K(17,true)]:[K(13),K(13,true)];
        CheckBrowser(browser,token);
        if(SendInput((uint)input.Length,input,40)!=input.Length){
            if(newTab)SendInput(2,[K(84,true),K(17,true)],40);
            else SendInput(1,[K(13,true)],40);
            throw new InvalidOperationException("O navegador não recebeu o atalho completo.");
        }
    }

    static AutomationElement? Address(Target browser)
    {
        var field=AutomationElement.FocusedElement;
        if(field==null || field.Current.ProcessId!=browser.Pid || field.Current.ControlType!=ControlType.Edit ||
            field.Current.IsPassword || !field.Current.IsEnabled || field.Current.IsOffscreen)return null;
        var root=AutomationElement.FromHandle(browser.Handle);
        bool toolbar=false;
        for(var a=field;a!=null;a=TreeWalker.RawViewWalker.GetParent(a)){
            if(a.Current.ControlType==ControlType.Document)return null;
            if(a.Current.ControlType==ControlType.ToolBar)toolbar=true;
            if(Automation.Compare(a,root))return toolbar?field:null;
        }
        return null;
    }

    public static async Task<string> NewTab(Target browser,string? search,CancellationToken token)
    {
        CheckBrowser(browser,token);
        var old=Tabs(browser,"",token);
        if(old.Count==0 || old.Count(Selected)!=1)return "Não consegui identificar a aba atual.";
        BrowserKey(browser,true,token);
        AutomationElement? created=null;
        for(int i=0;i<18;i++){
            await Task.Delay(70,token);
            CheckBrowser(browser,token);
            var now=Tabs(browser,"",token);
            if(now.Count!=old.Count+1 || now.Count(Selected)!=1)continue;
            var selected=now.Single(Selected);
            if(old.Any(t=>Automation.Compare(t,selected)))continue;
            created=selected;break;
        }
        if(created==null)return "Pausada · não confirmei a nova aba.";
        if(search==null)return "Aba selecionada · nova aba.";
        var address=Address(browser);
        if(address==null || !address.TryGetCurrentPattern(ValuePattern.Pattern,out var p))
            return "Pausada · não identifiquei a barra de endereço.";
        var value=(ValuePattern)p;
        if(value.Current.IsReadOnly || value.Current.Value.Length!=0 || !Selected(created))
            return "Pausada · barra ocupada ou aba alterada.";
        var url="https://www.google.com/search?q="+Uri.EscapeDataString(search);
        CheckBrowser(browser,token);
        if(!address.Current.HasKeyboardFocus)return "Pausada · a barra perdeu o foco.";
        value.SetValue(url);
        await Task.Delay(120,token);
        if(Address(browser) is not {} fresh || !Automation.Compare(fresh,address) ||
            !Selected(created) || value.Current.Value!=url)return "Pausada · não confirmei o endereço. Não pressionei Enter.";
        BrowserKey(browser,false,token);
        for(int i=0;i<40;i++){
            await Task.Delay(125,token);
            CheckBrowser(browser,token);
            if(!Selected(created))break;
            var title=VoicePlanner.Clean(created.Current.Name);
            if(title.Contains(VoicePlanner.Clean(search)) && title.Contains("google") && !title.Contains("google com search"))
                return "Pesquisa enviada ao Google · "+search+". Confira os resultados.";
        }
        return "Pausada · pesquisa enviada, sem confirmação da página de resultados.";
    }
}
