using Aldebaran.Desktop.Core;
using System.Windows.Automation;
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
    // Only fixed shortcuts. The address comes from the local folder allowlist, never speech.
    static void Shortcut(ushort modifier,ushort key,nint expected,CancellationToken token)
    {
        foreach(int code in new int[]{1,2,13,16,17,18,27,91,92,key})
            if(WindowDesktop.GetAsyncKeyState(code)<0)throw new InvalidOperationException("Teclado ou mouse em uso.");
        KeyInput K(ushort k,bool up=false)=>new(){type=1,key=k,flags=up?2u:0u};
        KeyInput[] keys=modifier==0?[K(key),K(key,true)]:[K(modifier),K(key),K(key,true),K(modifier,true)];
        token.ThrowIfCancellationRequested();
        if(expected==0 || Foreground!=expected)throw new InvalidOperationException("O foco mudou antes do atalho.");
        if(SendInput((uint)keys.Length,keys,40)!=keys.Length){
            KeyInput[] release=modifier==0?[K(key,true)]:[K(key,true),K(modifier,true)];
            SendInput((uint)release.Length,release,40);
            throw new InvalidOperationException("Atalho incompleto.");
        }
    }

    static AutomationElement Explorer(nint h)
    {
        var root=AutomationElement.FromHandle(h);
        if(Foreground!=h || root.Current.ClassName!="CabinetWClass" ||
           ProcessName(new Target(h,root.Current.ProcessId,""))!="explorer")
            throw new InvalidOperationException("O Explorador perdeu o foco.");
        return root;
    }

    static async Task<nint> Explore(string location,CancellationToken token)
    {
        if(location!="AppsFolder" && !Folders.ContainsValue(location))throw new InvalidDataException();
        var previous=Foreground;
        var old=WindowDesktop.List().Select(t=>t.Handle).ToHashSet();
        Shortcut(91,69,previous,token); // Win+E
        for(int i=0;i<50;i++){
            await Task.Delay(90,token);
            var h=Foreground;
            if(h==0 || h==previous || old.Contains(h))continue;
            var root=Explorer(h);
            if(root.Current.Name.Length==0)continue;
            await Task.Delay(680,token);
            Shortcut(17,76,h,token); // Ctrl+L
            for(int j=0;j<35;j++){
                if(j==15)Shortcut(17,76,h,token);
                await Task.Delay(65,token);
                var field=AutomationElement.FocusedElement;
                if(field==null || field.Current.ProcessId!=root.Current.ProcessId ||
                    field.Current.ControlType!=ControlType.Edit || field.Current.IsPassword ||
                    VoicePlanner.Clean(field.Current.Name) is not ("barra de enderecos" or "address bar" or "endereco" or "address") ||
                    !field.TryGetCurrentPattern(ValuePattern.Pattern,out var p))continue;
                var value=(ValuePattern)p;
                var address="shell:"+location;
                Explorer(h);
                if(!field.Current.HasKeyboardFocus)continue;
                value.SetValue(address);
                await Task.Delay(100,token);
                if(!field.Current.HasKeyboardFocus || value.Current.Value!=address)break;
                Shortcut(0,13,h,token);
                return h;
            }
            throw new InvalidOperationException("Não confirmei a barra de endereços do Explorador.");
        }
        throw new InvalidOperationException("Não identifiquei uma nova janela do Explorador.");
    }

    static async Task ClickApplication(nint h,string name,CancellationToken token)
    {
        bool Apps(AutomationElement root)=>Regex.IsMatch(VoicePlanner.Clean(root.Current.Name),@"^(applications|aplicativos)( |$)");
        var view=new PropertyCondition(AutomationElement.ClassNameProperty,"UIItemsView");
        var item=new AndCondition(new PropertyCondition(AutomationElement.ClassNameProperty,"UIItem"),
            new PropertyCondition(AutomationElement.NameProperty,name));
        for(int i=0;i<55;i++){
            await Task.Delay(100,token);
            var root=Explorer(h);
            if(!Apps(root))continue;
            var list=root.FindFirst(TreeScope.Descendants,view);
            if(list==null)continue;
            var icon=list.FindFirst(TreeScope.Children,item);
            if(icon!=null && !icon.Current.IsOffscreen){
                var bounds=icon.Current.BoundingRectangle;
                await AgentPointer.Show(bounds,"Abrir "+name,token);
                if(!Apps(Explorer(h)) || icon.Current.Name!=name || icon.Current.BoundingRectangle!=bounds ||
                    icon.Current.IsOffscreen || !icon.Current.IsEnabled || !Automation.Compare(icon,list.FindFirst(TreeScope.Children,item)))
                    throw new InvalidOperationException("O ícone mudou. Não abri.");
                token.ThrowIfCancellationRequested();
                ((InvokePattern)icon.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                return;
            }
            if(list.TryGetCurrentPattern(ScrollPattern.Pattern,out var p) && p is ScrollPattern scroll &&
                scroll.Current.VerticallyScrollable && scroll.Current.VerticalScrollPercent<100){
                Explorer(h);
                scroll.Scroll(ScrollAmount.NoAmount,ScrollAmount.LargeIncrement);
            }
        }
        throw new InvalidOperationException("Não localizei o ícone na pasta Aplicativos.");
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
        var folder=await Explore("AppsFolder",token);
        await ClickApplication(folder,entry.Name,token);
        var process=WindowIntent.ProcessFor(requested);
        for(int i=0;i<50;i++){
            await Task.Delay(100,token);
            var visible=WindowDesktop.List();
            var candidates=visible.Where(w=>process!=null?ProcessName(w)==process:
                !before.Contains(w.Handle) && (ProcessName(w)==requested || (" "+VoicePlanner.Clean(w.Title)+" ").Contains(" "+requested+" "))).ToList();
            if(candidates.Count==0)continue;
            var match=candidates.FirstOrDefault(w=>w.Handle==Foreground);
            if(match==null && candidates.Count==1 && !before.Contains(candidates[0].Handle) && i>=8){
                if(Foreground!=original && Foreground!=folder)continue;
                await Focus(candidates[0],token);
                match=candidates[0];
            }
            if(match!=null && match.Handle==Foreground && !IsIconic(match.Handle)){
                // Close only our fresh, single-tab Applications view, never an existing Explorer.
                try{
                    var root=AutomationElement.FromHandle(folder);
                    var tabs=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem));
                    if(root.Current.ClassName=="CabinetWClass" && tabs.Count==1 &&
                        Regex.IsMatch(VoicePlanner.Clean(root.Current.Name),@"^(applications|aplicativos)( |$)") &&
                        !token.IsCancellationRequested && Foreground==match.Handle &&
                        root.TryGetCurrentPattern(WindowPattern.Pattern,out var pattern))
                        ((WindowPattern)pattern).Close();
                }catch(InvalidOperationException){}catch(ElementNotAvailableException){}
                return "Abri "+entry.Name+".";
            }
        }
        return "Pausada · pedi para abrir "+entry.Name+", mas não confirmei o foco.";
    }

}
