global using System.IO;
global using System.Net.Http;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using Aldebaran.Desktop.Core;
using Frame=Aldebaran.Desktop.Core.Frame;

class WindowsSmoke
{
    [STAThread]
    public static int Main(){
        var app=new Application();
        var panel=new StackPanel{Margin=new Thickness(20)};
        var field=new TextBox{Height=42,FontSize=18};
        System.Windows.Automation.AutomationProperties.SetName(field,"Nome da estrela");
        var button=new Button{Content="Verificar",Height=55,FontSize=18};
        var result=new TextBlock{Text="Aguardando",FontSize=25};
        var scroll=new ScrollViewer{Height=115,Content=new TextBlock{Text=string.Join("\n",Enumerable.Range(1,50)),FontSize=22}};
        panel.Children.Add(field);panel.Children.Add(button);panel.Children.Add(result);panel.Children.Add(scroll);
        var pad=new Border{Height=48,Background=System.Windows.Media.Brushes.Teal};
        panel.Children.Add(pad);
        bool dragged=false,down=false;
        pad.MouseLeftButtonDown+=(_,e)=>down=e.GetPosition(pad).X<90;
        pad.MouseLeftButtonUp+=(_,e)=>{
            dragged=down && e.GetPosition(pad).X>140;
            if(dragged)pad.Background=System.Windows.Media.Brushes.Orange;
        };
        int clicks=0;
        button.Click+=(_,_)=>{clicks++;result.Text="Confirmado "+field.Text;};
        var window=new Window{Width=465,Height=395,Title="Aldebaran · teste isolado",Content=panel,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        int exit=1;
        window.ContentRendered+=async (_,_)=>{
            try{
                var handle=new WindowInteropHelper(window).Handle;
                FocusOwn(handle);
                window.Activate();
                button.Focus();
                await Task.Delay(500);
                var target=new Target(handle,Environment.ProcessId,window.Title);
                var desktop=new WindowDesktop(target);
                var cfg=new Config(Provider.All.Single(x=>x.Name=="Ollama"),"simulado","",false,true,true,true);
                using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(45));
                using var cursor=AgentPointer.Start(stop.Token);
                await cursor.Idle("Teste",stop.Token);
                if(Environment.GetCommandLineArgs().Contains("--pixel")){
                    var shot=await desktop.Capture(stop.Token);
                    var p=pad.PointToScreen(new Point(45,24));
                    var click=new Step("click","ponto sem botão",(int)(p.X-shot.Left),(int)(p.Y-shot.Top));
                    await desktop.Prepare(click,shot,stop.Token);
                    if(!desktop.PixelClick)throw new Exception("Esperava alvo visual.");
                    await desktop.Execute(click,shot,stop.Token);
                    await Task.Delay(180);
                    if(!down)throw new Exception("O painel não recebeu o clique.");
                    Console.WriteLine("OK clique físico no painel sem Invoke");
                    exit=0;return;
                }
                if(Environment.GetCommandLineArgs().Contains("--input")){
                    field.Focus();
                    await Task.Delay(250);
                    var frame=await desktop.Capture(stop.Token);
                    var tab=new Step("key","mover foco",text:"tab");
                    await desktop.Prepare(tab,frame,stop.Token);
                    await desktop.Execute(tab,frame,stop.Token);
                    string? observed=null;
                    var after=frame;
                    foreach(int delay in new[]{100,230,450,750}){
                        await Task.Delay(delay,stop.Token);
                        after=await desktop.Capture(stop.Token);
                        observed=await desktop.Verify(tab,frame,after,stop.Token);
                        if(observed!=null)break;
                    }
                    Console.WriteLine($"Campo={field.IsKeyboardFocused} Botão={button.IsKeyboardFocused} Classe={System.Windows.Input.Keyboard.FocusedElement?.GetType().Name} Verificação={observed}"); if(!button.IsKeyboardFocused || observed==null)throw new Exception("Tab sem efeito");
                    Console.WriteLine("OK tecla Tab verificada");
                    var start=pad.PointToScreen(new Point(36,24));
                    var end=pad.PointToScreen(new Point(200,24));
                    var drag=new Step("drag","arrasto no teste",(int)(start.X-after.Left),(int)(start.Y-after.Top),
                        x2:(int)(end.X-after.Left),y2:(int)(end.Y-after.Top));
                    await desktop.Prepare(drag,after,stop.Token);
                    await desktop.Execute(drag,after,stop.Token);
                    await Task.Delay(150);
                    var next=await desktop.Capture(stop.Token);
                    if(!dragged || await desktop.Verify(drag,after,next,stop.Token)==null)throw new Exception("Arrasto sem efeito");
                    Console.WriteLine("OK arrasto dentro do painel isolado");
                    exit=0;return;
                }
                if(Environment.GetCommandLineArgs().Contains("--model")){
                    using var http=new HttpClient();
                    stop.CancelAfter(TimeSpan.FromSeconds(130));
                    var model=new TestVision(new Connector(http),desktop,target);
                    var real=new TaskEngine(model,desktop,(step,frame)=>Task.FromResult(
                        step.action=="click" && !desktop.PixelClick && step.control!=null && clicks==0 &&
                            (desktop.FocusOnly?field.Text=="":field.Text=="Orion") ||
                        step.action=="type" && field.IsKeyboardFocused && step.text=="Orion"),Console.WriteLine);
                    var answer=await real.Run(new Config(Provider.All.First(x=>x.ChatGPT),"padrão","",true,true,true,true),
                        "Selecione o campo Nome da estrela, digite Orion e clique em Verificar. Use os controles numerados. Leia o resultado final.",stop.Token);
                    Console.WriteLine(answer);
                    if(clicks!=1 || field.Text!="Orion" || result.Text!="Confirmado Orion" || !answer.Contains("Orion"))
                        throw new Exception("Ciclo visual incompleto.");
                    Console.WriteLine("OK ChatGPT recebeu apenas a janela sintética e completou a tarefa");
                    exit=0;return;
                }
                var plan=new Planner(field,button);
                var loop=new TaskEngine(plan,desktop,(_,_)=>Task.FromResult(true),Console.WriteLine);
                var message=await loop.Run(cfg,"Teste isolado",stop.Token);
                Console.WriteLine(message);
                if(message!="fim" || field.Text!="Orion" || clicks!=1 || result.Text!="Confirmado Orion" || scroll.VerticalOffset<=0)
                    throw new Exception("Efeito incompleto");
                Console.WriteLine("OK janela real, campo, valor, clique, rolagem e destaque");
                var before=await desktop.Capture(stop.Token);
                var chosen=plan.ButtonPoint(before);
                await desktop.Prepare(chosen,before,stop.Token);
                button.Content="Alterado";
                await Task.Delay(180);
                try{await desktop.Execute(chosen,before,stop.Token);throw new Exception("Executou alvo alterado");}
                catch(InvalidOperationException){if(clicks!=1)throw;Console.WriteLine("OK alvo alterado bloqueado");}
                var current=await desktop.Capture(stop.Token);
                var action=plan.ButtonPoint(current);
                await desktop.Prepare(action,current,stop.Token);
                var other=new Window{Owner=window,Width=210,Height=90,Title="Interrupção local"};
                other.Show();other.Activate();
                await Task.Delay(120);
                try{await desktop.Execute(action,current,stop.Token);throw new Exception("Executou com foco errado");}
                catch(InvalidOperationException){if(clicks!=1)throw;Console.WriteLine("OK foco incorreto bloqueado");}
                finally{other.Close();}
                exit=0;
            }catch(Exception ex){Console.WriteLine(ex);}
            finally{window.Close();}
        };
        app.Run(window);
        return exit;
    }

    // Focus own window: standard Win32 pattern used by app launchers.
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,IntPtr pid);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AttachThreadInput(uint a,uint b,bool attach);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    static bool FocusOwn(IntPtr h){
        var fg=GetForegroundWindow();
        var other=GetWindowThreadProcessId(fg,IntPtr.Zero);
        var mine=GetCurrentThreadId();
        AttachThreadInput(mine,other,true);
        ShowWindow(h,9);
        BringWindowToTop(h);
        var ok=SetForegroundWindow(h);
        AttachThreadInput(mine,other,false);
        return ok;
    }

    class TestVision(Connector connector,WindowDesktop desktop,Target target):IAIConnector{
        public async Task<Step> Plan(Config c,string prompt,Frame? frame,CancellationToken token){
            if(target.Pid!=Environment.ProcessId || GetForegroundWindow()!=target.Handle || frame==null)
                throw new Exception("Janela de ensaio sem foco");
            var map=desktop.Map=await Task.Run(()=>ControlMap.Read(target,frame,token),token);
            var response=await connector.Plan(c,prompt+ControlMap.Guidance+map.Describe(),frame,token);
            if(GetForegroundWindow()!=target.Handle)throw new Exception("Interrupção");
            Console.WriteLine(response.action+" #"+response.control);
            return map.Bind(response,frame);
        }
    }

    class Planner(TextBox field,Button button):IAIConnector
    {
        int i;
        public Step ButtonPoint(Frame frame){
            var p=button.PointToScreen(new Point(button.ActualWidth/2,button.ActualHeight/2));
            return new Step("click","teste",(int)((p.X-frame.Left)*frame.Width/frame.OriginalWidth),
                (int)((p.Y-frame.Top)*frame.Height/frame.OriginalHeight));
        }
        public Task<Step> Plan(Config c,string prompt,Frame? frame,CancellationToken token){
            Step At(string action,FrameworkElement element){
                var p=element.PointToScreen(new Point(element.ActualWidth/2,element.ActualHeight/2));
                return new(action,"controle de ensaio",(int)((p.X-frame!.Left)*frame.Width/frame.OriginalWidth),
                    (int)((p.Y-frame.Top)*frame.Height/frame.OriginalHeight));
            }
            return Task.FromResult<Step>(i++ switch{
                0=>new("detail","detalhar"),
                1=>At("click",field),
                2=>new("type","texto de ensaio",text:"Orion"),
                3=>At("click",button),
                4=>new("scroll","rolagem de ensaio",text:"down"),
                5=>At("mark",button),
                _=>new("answer","fim")
            });
        }
    }
}
