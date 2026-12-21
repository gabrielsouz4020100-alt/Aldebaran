global using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Aldebaran.Desktop.Core;
using Aldebaran.Desktop.Views;

// Ensaio isolado do Brave com o código real de navegação do produto.
class BraveNav
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    static readonly CancellationTokenSource Cts=new(TimeSpan.FromMinutes(2));
    static string profile="";
    static Target? owned;
    const string BravePath=@"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe";

    [STAThread]
    static async Task<int> Main(string[] args)
    {
        if(args.Contains("--native")){
            var ct=Cts.Token;
            if(WindowDesktop.List().Any(w=>w.Title is "Calculadora" or "Calculator") || CalculatorAction.Windows(ct).Any())throw new Exception("Calculadora em uso.");
            using var pointer=AgentPointer.Start(ct);
            var list=Task.Run(Navigation.IndexApps);
            var request=new Conversation().Resolve("Abrir a calculadora.");
            var name=VoicePlanner.AppRequest(request)!;
            try{
                var result=await Navigation.OpenInstalled(name,list,ct);
                Console.WriteLine(result);
                if(!result.StartsWith("Abri "))return 1;
                await Task.Delay(900);
                var h=CalculatorAction.Windows(ct).Single();
                if(h!=GetForegroundWindow())return 1;
                var window=WindowDesktop.List().Single(t=>t.Handle==h);
                var minimized=await Navigation.WindowCommand("minimize a calculadora",0,window,ct);
                Console.WriteLine(minimized);
                if(minimized!="Janela minimizada." || GetForegroundWindow()==h)return 1;
                var resumed=await Navigation.ResumeApp(name,ct);
                Console.WriteLine(resumed);
                if(resumed?.StartsWith("Retomei")!=true)return 1;
                if(h!=GetForegroundWindow())return 1;
                Console.WriteLine("OK aplicativo nativo restaurado em primeiro plano.");
            }finally{
                var h=CalculatorAction.Windows(ct).SingleOrDefault();
                if(h!=0 && h==GetForegroundWindow())
                    ((WindowPattern)AutomationElement.FromHandle(h).GetCurrentPattern(WindowPattern.Pattern)).Close();
            }
            await Task.Delay(700);
            try{
                var sum=await CalculatorAction.Compute("35*12",ct);
                Console.WriteLine(sum);
                return sum=="35*12 = 420"?0:1;
            }finally{
                var h=CalculatorAction.Windows(ct).SingleOrDefault();
                if(h!=0 && h==GetForegroundWindow())
                    ((WindowPattern)AutomationElement.FromHandle(h).GetCurrentPattern(WindowPattern.Pattern)).Close();
            }
        }
        var keep=args.Contains("--keep");
        var sfx=Suffix();
        var dir=Path.Combine(Path.GetTempPath(),"AldebaranBrave_"+sfx);
        Directory.CreateDirectory(dir);
        profile=Path.Combine(dir,"Profile");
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
            await Navigation.Focus(winA,Cts.Token);
            var afterA=VerifyFocus(winA,"teste azul "+sfx);
            Console.WriteLine($"DEPOIS A: handle={afterA.Handle} pid={Proc(afterA.Pid)} título='{afterA.Title}' foreground={(GetForegroundWindow()==winA.Handle)}");
            await Navigation.Focus(winB,Cts.Token);
            var afterB=VerifyFocus(winB,"teste verde "+sfx);
            Console.WriteLine($"DEPOIS B: handle={afterB.Handle} pid={Proc(afterB.Pid)} título='{afterB.Title}' foreground={(GetForegroundWindow()==winB.Handle)}");
            if(GetForegroundWindow()!=winB.Handle)throw new Exception("Foco não permaneceu na janela B.");
            // Fase 2 · uma janela com duas abas
            Launch(BravePath,"--new-window",Uri(abaA),Uri(abaV));
            Pause(4500);
            var tabs=await FindTabWindow(sfx);
            Console.WriteLine($"ABAS  : janela handle={tabs.Handle} pid={Proc(tabs.Pid)} título='{tabs.Title}' abas=[{string.Join(" | ",tabs.Tabs)}]");
            Console.WriteLine("Janela de abas em foco antes da seleção: "+(GetForegroundWindow()==tabs.Handle));
            var selectedBefore=Selected(tabs.Handle);
            Console.WriteLine(await Navigation.SelectBrowserTab("aba verde "+sfx,Cts.Token));
            var afterVerde=Selected(tabs.Handle);
            Console.WriteLine($"SELEÇÃO antes: '{selectedBefore}' | depois: '{afterVerde}' | foreground={(GetForegroundWindow()==tabs.Handle)}");
            if(!afterVerde.Contains("verde",StringComparison.OrdinalIgnoreCase))throw new Exception("Aba verde não foi confirmada como selecionada.");
            Console.WriteLine(await Navigation.SelectBrowserTab("aba azul "+sfx,Cts.Token));
            var afterAzul=Selected(tabs.Handle);
            Console.WriteLine($"SELEÇÃO depois (volta): '{afterAzul}'");
            if(!afterAzul.Contains("azul",StringComparison.OrdinalIgnoreCase))throw new Exception("Aba azul não foi confirmada como selecionada.");
            var browser=WindowDesktop.List().Single(w=>w.Handle==tabs.Handle);
            foreach(var direction in new[]{"next","previous"}){
                Console.WriteLine(await Navigation.MoveTab(browser,direction,Cts.Token));
                if(!Selected(tabs.Handle).Contains(direction=="next"?"verde":"azul",StringComparison.OrdinalIgnoreCase))throw new Exception("Seleção relativa falhou");
            }
            owned=browser;
            var search=args.Contains("--search");
            var outcome=await Navigation.NewTab(browser,search?"estrela Aldebaran":null,Cts.Token);
            Console.WriteLine(outcome);
            if(!outcome.StartsWith(search?"Pesquisa enviada":"Aba selecionada")){
                var focused=AutomationElement.FocusedElement;
                if(focused?.Current.ProcessId==browser.Pid){
                    for(var a=focused;a!=null && a.Current.ProcessId==browser.Pid;a=TreeWalker.RawViewWalker.GetParent(a))
                        Console.WriteLine(a.Current.ControlType.ProgrammaticName+" "+a.Current.AutomationId);
                }
                throw new Exception("Nova aba ou pesquisa sem confirmação.");
            }
            Console.WriteLine("OK duas janelas Brave localizadas, focadas e comparadas (handle, PID, título).");
            Console.WriteLine("OK abas selecionadas nos dois sentidos com evidência de seleção.");
            return 0;
        }catch(Exception ex){
            Console.WriteLine("FALHOU · "+ex.Message);
            return 1;
        }finally{
            if(keep)Console.WriteLine("--keep: janelas de teste preservadas (sufixo "+sfx+").");
            else Cleanup(sfx);
            if(!keep && Directory.GetParent(dir)?.FullName==Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
                Path.GetFileName(dir)=="AldebaranBrave_"+sfx){
                await Task.Delay(3200);
                try{Directory.Delete(dir,true);}catch(IOException){Console.WriteLine("Perfil temporário ainda ocupado.");}
            }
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
        info.ArgumentList.Add("--user-data-dir="+profile);
        info.ArgumentList.Add("--no-first-run");
        info.ArgumentList.Add("--no-default-browser-check");
        info.ArgumentList.Add("--disable-sync");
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
        return selected.Single();
    }

    static void Cleanup(string sfx){
        foreach(var w in WindowDesktop.List()){
            if(Proc(w.Pid)!="brave")continue;
            if(!(owned?.Handle==w.Handle && owned.Pid==w.Pid) && (!VoicePlanner.Clean(w.Title).StartsWith("aldebaran ") || !VoicePlanner.Clean(w.Title).Contains(VoicePlanner.Clean(sfx))))continue;
            try{
                var a=AutomationElement.FromHandle(w.Handle);
                if(a.TryGetCurrentPattern(WindowPattern.Pattern,out var p))((WindowPattern)p).Close();
                Console.WriteLine("Janela de teste fechada: '"+w.Title+"'");
            }catch(Exception ex){Console.WriteLine("Não fechei '"+w.Title+"': "+ex.Message);}
        }
    }
}
