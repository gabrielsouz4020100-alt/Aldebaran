global using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Aldebaran.Desktop.Core;
using Aldebaran.Desktop.Views;

// Ensaio isolado do Brave com o código real de navegação do produto.
// Regra do guia: se o Windows recusar o foco, esperar o usuário ativar a janela.
// Nunca enviar teclas a outra janela e nunca burlar permissão de foco.
class BraveNav
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    static readonly CancellationTokenSource Cts=new(TimeSpan.FromMinutes(10));
    const string BravePath=@"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe";

    [STAThread]
    static async Task<int> Main(string[] args)
    {
        var keep=args.Contains("--keep");
        var sfx=Suffix();
        var dir=Path.Combine(Path.GetTempPath(),"AldebaranBrave_"+sfx);
        Directory.CreateDirectory(dir);
        var azul=Page(dir,"Aldebaran Teste Azul "+sfx);
        var verde=Page(dir,"Aldebaran Teste Verde "+sfx);
        var abaA=Page(dir,"Aldebaran Aba Azul "+sfx);
        var abaV=Page(dir,"Aldebaran Aba Verde "+sfx);
        try{
            if(!File.Exists(BravePath)){Console.WriteLine("ERRO brave.exe ausente em "+BravePath);return 1;}
            // Fase 1 · duas janelas com títulos únicos
            Launch(BravePath,"--new-window",Uri(azul));
            Pause(3500);
            Launch(BravePath,"--new-window",Uri(verde));
            Pause(3500);
            var winA=await Find("teste azul "+sfx,"janela azul");
            var winB=await Find("teste verde "+sfx,"janela verde");
            Console.WriteLine($"ANTES  A: handle={winA.Handle} pid={Proc(winA.Pid)} título='{winA.Title}'");
            Console.WriteLine($"ANTES  B: handle={winB.Handle} pid={Proc(winB.Pid)} título='{winB.Title}'");
            await FocusWithGrace(winA,"Aldebaran Teste Azul "+sfx);
            var afterA=VerifyFocus(winA,"teste azul "+sfx);
            Console.WriteLine($"DEPOIS A: handle={afterA.Handle} pid={Proc(afterA.Pid)} título='{afterA.Title}' foreground={(GetForegroundWindow()==winA.Handle)}");
            await FocusWithGrace(winB,"Aldebaran Teste Verde "+sfx);
            var afterB=VerifyFocus(winB,"teste verde "+sfx);
            Console.WriteLine($"DEPOIS B: handle={afterB.Handle} pid={Proc(afterB.Pid)} título='{afterB.Title}' foreground={(GetForegroundWindow()==winB.Handle)}");
            if(GetForegroundWindow()!=winB.Handle)throw new Exception("Foco não permaneceu na janela B.");
            // Fase 2 · uma janela com duas abas
            Launch(BravePath,"--new-window",Uri(abaA),Uri(abaV));
            Pause(4500);
            var tabs=await FindTabWindow(sfx);
            Console.WriteLine($"ABAS  : janela handle={tabs.Handle} pid={Proc(tabs.Pid)} título='{tabs.Title}' abas=[{string.Join(" | ",tabs.Tabs)}]");
            var selectedBefore=Selected(tabs.Handle);
            await SelectTabWithGrace(tabs,"aba verde "+sfx);
            var afterVerde=Selected(tabs.Handle);
            Console.WriteLine($"SELEÇÃO antes: '{selectedBefore}' | depois: '{afterVerde}' | foreground={(GetForegroundWindow()==tabs.Handle)}");
            if(!afterVerde.Contains("verde",StringComparison.OrdinalIgnoreCase))throw new Exception("Aba verde não foi confirmada como selecionada.");
            await SelectTabWithGrace(tabs,"aba azul "+sfx);
            var afterAzul=Selected(tabs.Handle);
            Console.WriteLine($"SELEÇÃO depois (volta): '{afterAzul}'");
            if(!afterAzul.Contains("azul",StringComparison.OrdinalIgnoreCase))throw new Exception("Aba azul não foi confirmada como selecionada.");
            Console.WriteLine("OK duas janelas Brave localizadas, focadas e comparadas (handle, PID, título).");
            Console.WriteLine("OK abas selecionadas nos dois sentidos com evidência de seleção.");
            return 0;
        }catch(TimeoutException ex){
            Console.WriteLine("FOCO PENDENTE · "+ex.Message);
            Console.WriteLine("Peça ao usuário para clicar na janela de teste e rode novamente.");
            return 3;
        }catch(Exception ex){
            Console.WriteLine("FALHOU · "+ex.Message);
            return 1;
        }finally{
            if(keep)Console.WriteLine("--keep: janelas de teste preservadas (sufixo "+sfx+").");
            else Cleanup(sfx);
            try{Directory.Delete(dir,true);}catch{}
        }
    }

    static string Suffix(){
        const string chars="ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var random=Random.Shared;
        return new string(Enumerable.Range(0,4).Select(_=>chars[random.Next(chars.Length)]).ToArray());
    }

    static string Page(string dir,string title){
        var path=Path.Combine(dir,title.Replace(" ","_")+".html");
        var html="<!doctype html><meta charset=utf-8><title>"+title+"</title>"
            +"<style>body{background:#10192a;color:white;font:24px Segoe UI;text-align:center;margin-top:14vh}</style>"
            +"<small>ALDEBARAN · TESTE LOCAL</small><h1>"+title+"</h1><p>Ensaio isolado · nenhum dado pessoal.</p>";
        File.WriteAllText(path,html,new UTF8Encoding(false));
        return path;
    }

    static string Uri(string path)=>new Uri(path).AbsoluteUri;
    static void Pause(int ms)=>Thread.Sleep(ms);

    static void Launch(string brave,params string[] urls){
        var info=new ProcessStartInfo(brave){UseShellExecute=false};
        info.ArgumentList.Add("--new-window");
        foreach(var u in urls)info.ArgumentList.Add(u);
        Process.Start(info);
    }

    static string Proc(int pid){
        try{return Process.GetProcessById(pid).ProcessName;}catch{return "?";}
    }

    static async Task<Target> Find(string query,string label,int seconds=30){
        query=VoicePlanner.Clean(query);
        var sw=Stopwatch.StartNew();
        while(true){
            var now=WindowDesktop.List();
            var matches=WindowIntent.Matches(query,now.Select(w=>(w.Title,Proc(w.Pid))));
            if(matches.Length==1){
                var target=now[matches[0]];
                if(target.Handle==0)throw new Exception(label+": handle inválido");
                return target;
            }
            if(sw.Elapsed.TotalSeconds>seconds)
                throw new Exception(label+": espera 1 janela, encontrei "+matches.Length+" após "+seconds+" s"+
                    (matches.Length==0?"":" ["+string.Join(" | ",matches.Select(i=>now[i].Title))+"]"));
            await Task.Delay(1000,Cts.Token);
        }
    }

    static (nint Handle,int Pid,string Title) VerifyFocus(Target t,string query){
        var a=AutomationElement.FromHandle(t.Handle);
        var title=a.Current.Name;
        if(a.Current.ProcessId!=t.Pid)throw new Exception("A janela mudou de processo durante o ensaio.");
        if(!VoicePlanner.Clean(title).Contains(VoicePlanner.Clean(query)))
            throw new Exception("Título não confirma o alvo: '"+title+"'");
        if(GetForegroundWindow()!=t.Handle)throw new Exception("Janela não está em foreground após foco.");
        return (t.Handle,a.Current.ProcessId,title);
    }

    static async Task FocusWithGrace(Target t,string label){
        try{await Navigation.Focus(t,Cts.Token);}
        catch(InvalidOperationException ex)when(ex.Message.Contains("não ativou")){
            Console.WriteLine("FOCO RECUSADO pelo Windows para '"+label+"'.");
            Console.WriteLine(">>> CLIQUE NA JANELA '"+label+"' · aguardando até 120 segundos <<<");
            var sw=Stopwatch.StartNew();
            while(sw.Elapsed.TotalSeconds<120){
                await Task.Delay(500,Cts.Token);
                if(GetForegroundWindow()==t.Handle){
                    Console.WriteLine("Janela ativada pelo usuário. Continuando.");
                    return;
                }
            }
            throw new TimeoutException("o usuário não ativou '"+label+"' em 120 s.");
        }
    }

    static async Task<(nint Handle,int Pid,string Title,string[] Tabs)> FindTabWindow(string sfx,int seconds=30){
        var sw=Stopwatch.StartNew();
        while(true){
            foreach(var w in WindowDesktop.List()){
                if(Proc(w.Pid)!="brave")continue;
                try{
                    var root=AutomationElement.FromHandle(w.Handle);
                    var items=root.FindAll(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem))
                        .Cast<AutomationElement>().ToList();
                    var names=items.Select(i=>i.Current.Name).Where(n=>n!=null&&VoicePlanner.Clean(n!).Contains(VoicePlanner.Clean("Aldebaran Aba"))).ToArray();
                    if(names.Length>=2&&names.Any(n=>VoicePlanner.Clean(n!).Contains(VoicePlanner.Clean(sfx))))
                        return (w.Handle,w.Pid,w.Title,names);
                }catch(ElementNotAvailableException){}
            }
            if(sw.Elapsed.TotalSeconds>seconds)
                throw new Exception("Janela com duas abas de teste não encontrada após "+seconds+" s (sufixo "+sfx+").");
            await Task.Delay(1500,Cts.Token);
        }
    }

    static string Selected(nint handle){
        var root=AutomationElement.FromHandle(handle);
        var items=root.FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.TabItem))
            .Cast<AutomationElement>().ToList();
        var selected=items.Where(i=>i.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var p)&&
            ((SelectionItemPattern)p).Current.IsSelected).Select(i=>i.Current.Name).ToArray();
        var title=root.Current.Name;
        return $"título='{title}' selecionada=[{string.Join(" | ",selected)}]";
    }

    static async Task SelectTabWithGrace((nint Handle,int Pid,string Title,string[] Tabs) tabs,string query){
        query=VoicePlanner.Clean(query);
        string? result=null;
        for(int attempt=1;attempt<=4&&result==null;attempt++){
            try{
                result=await Navigation.SelectBrowserTab(query,Cts.Token);
                Console.WriteLine($"SelectBrowserTab('{query}') [tentativa {attempt}] → {result}");
            }catch(InvalidOperationException ex)when(ex.Message.Contains("não ativou")){
                await FocusGraceFor(tabs.Handle,"janela de teste das abas");
                result=await Navigation.SelectBrowserTab(query,Cts.Token);
                Console.WriteLine($"SelectBrowserTab('{query}') [retry pós-usuário] → {result}");
            }
            if(result!=null&&!result.StartsWith("Aba selecionada"))await Task.Delay(2500,Cts.Token);
        }
        if(result==null||!result.StartsWith("Aba selecionada"))throw new Exception("Seleção não confirmada: "+result);
    }

    static async Task FocusGraceFor(nint handle,string label){
        if(GetForegroundWindow()==handle)return;
        Console.WriteLine("FOCO RECUSADO pelo Windows para '"+label+"'.");
        Console.WriteLine(">>> CLIQUE NA JANELA '"+label+"' · aguardando até 120 segundos <<<");
        var sw=Stopwatch.StartNew();
        while(sw.Elapsed.TotalSeconds<120){
            await Task.Delay(500,Cts.Token);
            if(GetForegroundWindow()==handle){
                Console.WriteLine("Janela ativada pelo usuário. Continuando.");
                return;
            }
        }
        throw new TimeoutException("o usuário não ativou '"+label+"' em 120 s.");
    }

    static void Cleanup(string sfx){
        foreach(var w in WindowDesktop.List()){
            if(Proc(w.Pid)!="brave")continue;
            if(!VoicePlanner.Clean(w.Title).Contains(VoicePlanner.Clean(sfx)))continue;
            try{
                var a=AutomationElement.FromHandle(w.Handle);
                if(a.TryGetCurrentPattern(WindowPattern.Pattern,out var p))((WindowPattern)p).Close();
                Console.WriteLine("Janela de teste fechada: '"+w.Title+"'");
            }catch(Exception ex){Console.WriteLine("Não fechei '"+w.Title+"': "+ex.Message);}
        }
    }
}
