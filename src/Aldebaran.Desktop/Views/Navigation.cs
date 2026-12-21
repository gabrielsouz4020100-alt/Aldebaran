using Aldebaran.Desktop.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace Aldebaran.Desktop.Views;

static partial class Navigation
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] static extern bool ShowWindowAsync(nint window,int mode);
    [DllImport("user32")] static extern bool IsIconic(nint window);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window,out int pid);
    [DllImport("user32")] static extern bool AttachThreadInput(uint mine,uint other,bool attach);
    [DllImport("user32")] static extern bool BringWindowToTop(nint window);
    [DllImport("user32")] static extern bool IsWindowEnabled(nint window);

    // Only for an explicit focus request. Never synthesize Alt or click another app.
    static void RetryFocus(nint handle,nint previous,int expectedPid,CancellationToken token)
    {
        if(previous==0 || previous!=GetForegroundWindow() || !IsWindowEnabled(handle))return;
        foreach(int key in new[]{1,2,16,17,18,27,91,92})
            if(WindowDesktop.GetAsyncKeyState(key)<0)return;
        var mine=GetCurrentThreadId();
        var other=GetWindowThreadProcessId(previous,out _);
        if(other==0 || mine==other || !AttachThreadInput(mine,other,true))return;
        try{
            GetWindowThreadProcessId(handle,out int pid);
            if(pid==expectedPid && previous==GetForegroundWindow() && !token.IsCancellationRequested){
                BringWindowToTop(handle);
                if(GetForegroundWindow()==previous)SetForegroundWindow(handle);
            }
        }finally{AttachThreadInput(mine,other,false);}
    }

    static readonly Dictionary<string,string> Folders=new(){
        ["downloads"]="Downloads",["documentos"]="Personal",["imagens"]="My Pictures",
        ["videos"]="My Video",["musicas"]="My Music",["area de trabalho"]="Desktop",
        ["este computador"]="MyComputerFolder",["explorador de arquivos"]="MyComputerFolder"
    };

    static async Task ShowWindow(nint handle,string action,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        GetWindowThreadProcessId(handle,out int expectedPid);
        var previous=GetForegroundWindow();
        if(!IsIconic(handle) && previous==handle)return;
        if(IsIconic(handle)){
            ShowWindowAsync(handle,9);
            for(int n=0;n<10 && IsIconic(handle);n++)await Task.Delay(40,token);
        }
        if(GetForegroundWindow()!=previous && GetForegroundWindow()!=handle)
            throw new InvalidOperationException("O foco mudou durante a restauração.");
        token.ThrowIfCancellationRequested();
        SetForegroundWindow(handle);
        for(int n=0;n<12 && GetForegroundWindow()!=handle;n++){
            await Task.Delay(50,token);
            var active=GetForegroundWindow();
            if(active==handle)break;
            if(active!=previous && active!=0)break; // Do not fight a manual switch.
            if(n==1)ShowWindowAsync(handle,5); // SW_SHOW preserves maximized windows.
            if(n==3){
                try{AutomationElement.FromHandle(handle).SetFocus();}
                catch(InvalidOperationException){}
            }
            if(n==5)RetryFocus(handle,previous,expectedPid,token);
        }
        GetWindowThreadProcessId(handle,out int currentPid);
        if(currentPid!=expectedPid || GetForegroundWindow()!=handle || IsIconic(handle)) throw new InvalidOperationException("O Windows não ativou a janela. Se houver uma caixa de diálogo, feche-a e repita.");
        if(action=="Janela" || action=="Retomar")return;
        var r=AutomationElement.FromHandle(handle).Current.BoundingRectangle;
        if(!r.IsEmpty) await AgentPointer.Show(new System.Windows.Rect(r.Left+Math.Min(r.Width/2,160),r.Top+30,2,2),action,token);
    }

    static string ProcessName(Target target)
    {
        try{
            using var p=Process.GetProcessById(target.Pid);
            var process=p.ProcessName.ToLowerInvariant();
            if(process=="applicationframehost" && target.Title is "Calculadora" or "Calculator"){
                // Minimized UWP hosts detach the content tree. Restore only,
                // then require the real CalculatorResults process before reporting success.
                if(IsIconic(target.Handle))return "calculatorapp";
                var display=AutomationElement.FromHandle(target.Handle).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty,"CalculatorResults"));
                if(display!=null && CalculatorAction.IsCalculator(display))return "calculatorapp";
            }
            return process;
        }catch(ElementNotAvailableException){return "";}
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return "";}
    }

    static Target[] Matching(string name)
    {
        var windows=WindowDesktop.List();
        return WindowIntent.Matches(name,windows.Select(w=>(w.Title,ProcessName(w))))
            .Select(i=>windows[i]).ToArray();
    }

    static string Ambiguous(Target[] matches)=>"Encontrei várias janelas. Diga parte do título. "+
        string.Join(" · ",matches.Take(3).Select(w=>w.Title[..Math.Min(65,w.Title.Length)]));

    public static async Task<string?> ResumeApp(string name,CancellationToken token)
    {
        if(WindowIntent.ProcessFor(name)==null)return null;
        var matches=Matching(name);
        if(matches.Length==0)return null;
        if(matches.Any(w=>w.Handle==GetForegroundWindow()))return "Retomei "+name+" · já em foco.";
        // EnumWindows returns top-level windows in Z order. An open request
        // resumes the frontmost instance. Explicit title requests stay strict.
        var choice=matches.FirstOrDefault(w=>!IsIconic(w.Handle))??matches[0];
        await Focus(choice,token);
        if(matches.Length>1)return "Retomei "+choice.Title;
        return "Retomei "+name+".";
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
            var matches=Matching(name);
            if(matches.Length==0)return "Não encontrei a janela "+name+".";
            if(matches.Length>1)return Ambiguous(matches);
            h=matches[0].Handle;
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

    public static async Task Focus(Target target,CancellationToken token)
    {
        if(AutomationElement.FromHandle(target.Handle).Current.ProcessId!=target.Pid)
            throw new InvalidOperationException("A janela mudou.");
        bool calc=ProcessName(target)=="calculatorapp";
        await ShowWindow(target.Handle,"Janela",token);
        if(calc){
            for(int i=0;i<15 && ProcessName(target)!="calculatorapp";i++)await Task.Delay(80,token);
            if(GetForegroundWindow()!=target.Handle || ProcessName(target)!="calculatorapp")
                throw new InvalidOperationException("Não confirmei a Calculadora após restaurar.");
        }
    }

    static List<AutomationElement> Tabs(Target browser,string query,CancellationToken token)
    {
        var root=AutomationElement.FromHandle(browser.Handle);
        var items=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem));
        var tabs=new List<AutomationElement>();
        foreach(AutomationElement item in items){
            token.ThrowIfCancellationRequested();
            if(query.Length!=0 && BrowserTab.Unique(query,[item.Current.Name])!=0)continue;
            if(!item.Current.IsEnabled || item.Current.ProcessId!=browser.Pid)continue;
            // Do not treat a tab simulated by a web page as a browser tab.
            var parent=TreeWalker.RawViewWalker.GetParent(item);
            for(int depth=0;parent!=null && depth<32;depth++){
                if(parent.Current.ControlType==ControlType.Document)break;
                if(Automation.Compare(parent,root)){tabs.Add(item);break;}
                parent=TreeWalker.RawViewWalker.GetParent(parent);
            }
        }
        return tabs;
    }

    // A bare site name is a tab shortcut only in the browser already in focus.
    public static async Task<string?> ClickVisibleTab(string query,CancellationToken token)
    {
        var active=Foreground;
        var browser=WindowDesktop.List().FirstOrDefault(w=>w.Handle==active && Browser(w));
        if(browser==null)return null;
        var tabs=Tabs(browser,query,token).Where(t=>!t.Current.IsOffscreen && !t.Current.BoundingRectangle.IsEmpty).Take(2).ToList();
        if(tabs.Count==0)return null;
        if(tabs.Count>1)return "Encontrei várias abas. Diga mais palavras do título.";
        return await SelectTab(browser,tabs[0],query,token);
    }

    public static async Task<string> SelectBrowserTab(string query,CancellationToken token,string? only=null)
    {
        var active=GetForegroundWindow();
        var browsers=WindowDesktop.List().Where(w=>ProcessName(w) is "chrome" or "msedge" or "brave" or "firefox")
            .Where(w=>only==null || ProcessName(w)==only).OrderByDescending(w=>w.Handle==active);
        const string unavailable="Não encontrei essa aba. Verifique o título e tente novamente.";
        const string multiple="Encontrei várias abas. Diga mais palavras do título.";
        Target? target=null;
        AutomationElement? tab=null;
        foreach(var browser in browsers){
            token.ThrowIfCancellationRequested();
            List<AutomationElement> tabs;
            try{tabs=Tabs(browser,query,token);}catch(ElementNotAvailableException){continue;}
            var index=BrowserTab.Unique(query,tabs.Select(t=>t.Current.Name));
            if(index==-1)continue;
            if(index==-2 || target!=null)return multiple;
            target=browser;
            tab=tabs[index];
            if(browser.Handle==active)break;
        }
        if(target==null || tab==null)return unavailable;
        if(GetForegroundWindow()!=active)return "Pausada · o foco mudou durante a busca.";
        await Focus(target,token);
        return await SelectTab(target,tab,query,token);
    }

    static async Task<string> SelectTab(Target target,AutomationElement tab,string query,CancellationToken token)
    {
        const string unavailable="Não consegui confirmar a aba.";
        if(!tab.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var selection) ||
            (query.Length!=0 && BrowserTab.Unique(query,[tab.Current.Name])!=0) || GetForegroundWindow()!=target.Handle)return unavailable;
        token.ThrowIfCancellationRequested();
        var pattern=(SelectionItemPattern)selection;
        if(!pattern.Current.IsSelected){
            var rect=tab.Current.BoundingRectangle;
            if(!tab.Current.IsOffscreen && !rect.IsEmpty && rect.Width>0 && rect.Height>0)
                await AgentPointer.Show(rect,"Selecionar aba",token);
            CheckBrowser(target,token);
            if(!tab.Current.IsEnabled || (query.Length!=0 && BrowserTab.Unique(query,[tab.Current.Name])!=0))return unavailable;
            if(!pattern.Current.IsSelected)pattern.Select();
        }
        // Chromium can publish the new window title before UI Automation updates selection.
        for(int i=0;i<15;i++){
            token.ThrowIfCancellationRequested();
            var window=AutomationElement.FromHandle(target.Handle);
            if(window.Current.ProcessId!=target.Pid)break;
            if(GetForegroundWindow()!=target.Handle)break;
            if(pattern.Current.IsSelected)
                return "Aba selecionada · "+tab.Current.Name;
            await Task.Delay(40,token);
        }
        return "Não consegui confirmar a seleção da aba.";
    }

    public static async Task<string> MoveTab(Target browser,string direction,CancellationToken token)
    {
        if(direction is not ("next" or "previous"))throw new InvalidDataException();
        var tabs=Tabs(browser,"",token);
        var index=tabs.FindIndex(Selected);
        if(index<0 || tabs.Count(Selected)!=1 || tabs.Count<2)return "Não encontrei outra aba neste navegador.";
        var next=(index+(direction=="next"?1:-1)+tabs.Count)%tabs.Count;
        return await SelectTab(browser,tabs[next],"",token);
    }

    static bool Selected(AutomationElement tab)=>tab.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var p)
        && ((SelectionItemPattern)p).Current.IsSelected;

    public static async Task<string?> Try(string speech,CancellationToken token)
    {
        var words=VoicePlanner.Clean(speech);
        var folder=Regex.Match(words,@"^(?:abra|abrir|abre|abri|va para|entre em|mostre)(?: a| o)? (?:pasta (?:de )?)?(.+)$");
        if(folder.Success && Folders.TryGetValue(folder.Groups[1].Value,out var location)){
            token.ThrowIfCancellationRequested();
            var hFolder=await Explore(location,token);
            await Task.Delay(650,token);
            var explorer=Explorer(hFolder);
            return "Solicitei a pasta "+folder.Groups[1].Value+" · "+explorer.Current.Name;
        }
        if(WindowIntent.Request(speech) is string find){
            var matches=Matching(find);
            if(matches.Length==0){
                if(find=="chatgpt brave")return await SelectBrowserTab("chatgpt",token,"brave");
                return "Não encontrei a janela "+find+".";
            }
            if(matches.Length>1 && WindowIntent.ProcessFor(find)==null)return Ambiguous(matches);
            await Focus(matches[0],token);
            return "Janela selecionada · "+matches[0].Title;
        }
        bool down=words is "role para baixo" or "rolar para baixo" or "desca a pagina";
        bool up=words is "role para cima" or "rolar para cima" or "suba a pagina";
        bool back=words is "voltar" or "volte" or "pagina anterior";
        bool next=words is "avancar" or "avance" or "proxima pagina";
        if(!down && !up && !back && !next)return null;
        var h=GetForegroundWindow();
        var root=AutomationElement.FromHandle(h);
        if(root.Current.ProcessId==Environment.ProcessId)return "Escolha outra janela por voz primeiro.";
        var active=new Target(h,root.Current.ProcessId,root.Current.Name);
        if((back||next) && Browser(active)){
            var surface=new WindowDesktop(active);
            string before="";
            surface.BrowserAddress(token,s=>{before=s;return true;});
            CheckBrowser(active,token);
            Shortcut(18,back?(ushort)37:(ushort)39,h,token);
            for(int i=0;i<12;i++){
                await Task.Delay(190,token);
                CheckBrowser(active,token);
                if(before.Length>0 && surface.BrowserAddress(token,s=>s.Length>0 && s!=before))
                    return back?"Voltei à página anterior.":"Avancei para a página seguinte.";
            }
            return "Pausada · não confirmei a mudança de endereço.";
        }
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
                var start=scroll.Current.VerticalScrollPercent;
                scroll.Scroll(ScrollAmount.NoAmount,down?ScrollAmount.LargeIncrement:ScrollAmount.LargeDecrement);
                for(int i=0;i<8;i++){
                    await Task.Delay(85,token);
                    if(Foreground!=h)break;
                    var end=scroll.Current.VerticalScrollPercent;
                    if(end>=0 && (down?end>start:end<start))return down?"Rolei para baixo.":"Rolei para cima.";
                }
                return "Pausada · não confirmei a rolagem.";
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
