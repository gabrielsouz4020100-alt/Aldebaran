using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    static string OpenInstalled(string name,CancellationToken token)
    {
        var requested=VoicePlanner.Clean(name);
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        dynamic folder=shell.NameSpace("shell:AppsFolder");
        var matches=new List<(string Id,string Name)>();
        foreach(dynamic item in folder.Items()){
            token.ThrowIfCancellationRequested();
            string title=item.Name;
            if(VoicePlanner.Clean(title)!=requested) continue;
            string id=item.Path;
            if(Regex.IsMatch(id,@"\A[A-Za-z0-9][A-Za-z0-9._-]*(?:![a-zA-Z0-9._-]+)?\z") &&
                !Regex.IsMatch(requested,@"\b(terminal|powershell|prompt|instalador|configuracoes|desinstalar|uninstall|cmd|console|script|administrador|remover|setup|install|regedit|executar)\b"))
                matches.Add((id,title));
        }
        if(matches.Count!=1) throw new InvalidOperationException("Não encontrei um aplicativo compatível com esse nome.");
        var entry=matches[0];
        token.ThrowIfCancellationRequested();
        using var launch=Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")){
            UseShellExecute=false,ArgumentList={@"shell:AppsFolder\"+entry.Id}});
        return "Solicitei a abertura de "+entry.Name+".";
    }

    async Task<string> VoiceTurn(string speech,Config config,CancellationToken token,string context="")
    {
        string words=VoicePlanner.Clean(speech);
        if(words is "pausar visao" or "pause a visao" or "desligar visao" or "desligue a visao"){
            Follow.IsOn=false;return "Visão pausada.";
        }
        if(words is "ativar visao" or "ative a visao" or "retomar visao"){
            Follow.IsOn=true;return "Acompanhando a janela ativa.";
        }
        if(VoicePlanner.Arithmetic(speech) is string expression){
            Status.Text="Calculando · "+expression;
            Via.Text="Calculadora local · sem envio externo";
            Via.Visibility=Visibility.Visible;
            return await Task.Run(()=>CalculatorAction.Compute(expression,token),token);
        }
        var handle=WinRT.Interop.WindowNative.GetWindowHandle(this);
        var previous=current;
        var navigation=await Task.Run(async ()=>await Navigation.WindowCommand(speech,handle,previous,token)
            ?? await Navigation.Try(speech,token),token);
        if(navigation!=null){
            Via.Text="Navegação local · Windows";Via.Visibility=Visibility.Visible;
            return navigation;
        }
        if(VoicePlanner.AppRequest(speech) is string name){
            VoicePlanner.Check(new Step("open","Abrir",text:name),speech);
            Status.Text="Buscando "+name+" nos aplicativos do Windows…";
            Via.Text="Via Windows · comando local";
            Via.Visibility=Visibility.Visible;
            var before=Navigation.Foreground;
            var result=await Task.Run(()=>OpenInstalled(name,token),token);
            for(int i=0;i<15 && Navigation.Foreground==before;i++)
                await Task.Delay(40,token);
            await Task.Run(()=>Navigation.PointToActive(token),token);
            return result;
        }
        if(VoicePlanner.Visual(speech)){
            if(!Follow.IsOn)return "Visão pausada. Diga “ativar visão”.";
            RefreshFocus();
            if(current==null)return "Traga a janela desejada para a frente e repita.";
            bool type=Regex.IsMatch(words,@"\b(digite|preencha|escreva)\b");
            bool click=type || Regex.IsMatch(words,@"\b(clique|clica|toque|pressione|selecione)\b");
            return await Inspect(current,speech,config with{Screen=true,Mouse=click,Keyboard=type},token);
        }
        Status.Text= "Consultando · "+config.Provider.Name;
        var connector=new Connector(Http);
        Step step;
        using(var request=CancellationTokenSource.CreateLinkedTokenSource(token)){
            request.CancelAfter(TimeSpan.FromSeconds(config.Provider.ChatGPT?55:24));
            try{step=await VoicePlanner.Plan(connector,config,speech,request.Token,context);}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){
                return "O modelo demorou para responder. Repita o pedido.";
            }
        }
        token.ThrowIfCancellationRequested();
        Via.Text="Via "+(connector.Route??config.Provider.Name);
        Via.Visibility=Visibility.Visible;
        if(step.action=="answer") return step.message;
        Status.Text="Executando · "+step.text;
        if(step.action is "navigate" or "window" or "open"){
            var local=step.action=="open"?"abra "+step.text:step.text!;
            var result=await Task.Run(async ()=>await Navigation.WindowCommand(local,handle,previous,token)
                ?? await Navigation.Try(local,token),token);
            if(result!=null)return result;
            if(step.action=="open")return await Task.Run(()=>OpenInstalled(step.text!,token),token);
            throw new InvalidDataException("Não encontrei a janela ou o controle pedido.");
        }
        if(step.action!="calculator")throw new InvalidDataException("Ação não reconhecida.");
        return await Task.Run(()=>CalculatorAction.Compute(step.text!,token),token);
    }

    CallSession? live;
    Process? callWorker;
    bool muted;
    void ToggleMute(object sender,RoutedEventArgs e)
    {
        if(callWorker==null || callWorker.HasExited)return;
        Mute.IsEnabled=false;
        try{
            callWorker.StandardInput.WriteLine(muted?"resume":"mute");
            CallState.Text=muted?"Retomando…":"Pausando microfone…";
            muted=!muted;
        }catch(IOException){StopNow();}
    }
    void InterruptTurn(object sender,RoutedEventArgs e)
    {
        live?.Interrupt();
        dialog?.Hide();
        LiveResult.Text="Ação cancelada. Continuo ouvindo.";
    }

    async Task<string> ExecuteRequest(string speech,Config cfg,Conversation memory,CancellationToken token)
    {
        var replies=new List<string>();
        foreach(var clause in Conversation.Split(speech)){
            token.ThrowIfCancellationRequested();
            var request=memory.Resolve(clause);
            var result=await VoiceTurn(request,cfg,token,memory.Context);
            token.ThrowIfCancellationRequested();
            memory.Remember(request,result);
            replies.Add(result);
            if(live!=null)LiveResult.Text=string.Join("\n",replies);
            if(result.EndsWith('?') || Regex.IsMatch(result,@"^(Não |Encontrei |Ação |Interrompido|Visão pausada|O modelo demorou|Traga a janela)"))break;
        }
        return string.Join("\n",replies);
    }

    async void HandsFree(object sender,RoutedEventArgs e)
    {
        if(running!=null) return;
        var provider=(Provider)Motor.SelectedItem;
        var model=provider.Router && Model.Text.Trim()=="auto"?"auto:fast":Model.Text.Trim();
        var cfg=new Config(provider,model,provider.GetKey(Key.Password),true,false,false,false);
        await Busy(async token=>{
            using var pointer=AgentPointer.Start(token);
            await pointer.Idle("Iniciando",token);
            Screen.IsOn=false;
            Meter.Visibility=Heard.Visibility=Visibility.Visible;
            Meter.Value=0;
            Heard.Text="Preparando o microfone…";
            Prompt.Text="";
            Result.Text="Pode falar enquanto trabalho. Diga “cancelar” para interromper a tarefa ou “parar de ouvir” para encerrar.";
            Via.Visibility=Visibility.Collapsed;
            Status.Text="Iniciando reconhecimento local…";
            var info=WhisperInfo();
            info.RedirectStandardInput=true;
            info.ArgumentList.Add("--call");
            using var worker=Process.Start(info)!;
            callWorker=worker;muted=false;
            void StopWorker(){
                try{if(!worker.HasExited)worker.Kill(true);}catch(InvalidOperationException){}
            }
            using var reg=token.Register(StopWorker);
            var memory=new Conversation();
            var session=live=new CallSession();
            void Report(string text){Result.Text=LiveResult.Text=text;}
            void State(string detail){
                CallState.Text=(muted?"Microfone pausado":"● Microfone ativo · "+detail)+(session.Waiting>0?$" · {session.Waiting} na fila":"");
            }
            var consumer=session.Consume(async (speech,turn)=>{
                var work=Stopwatch.StartNew();
                State("Executando · pode continuar falando");
                Status.Text="Interpretando pedido…";
                BreakAction.IsEnabled=true;
                await pointer.Idle("Executando",turn);
                Via.Visibility=Visibility.Collapsed;
                try{
                    var response=await ExecuteRequest(speech,cfg,memory,turn);
                    turn.ThrowIfCancellationRequested();
                    Report(response);
                    Status.Text=$"Ação em {work.Elapsed.TotalSeconds:0.0} s · "+(Via.Visibility==Visibility.Visible?Via.Text:provider.Name);
                }finally{
                    BreakAction.IsEnabled=false;
                    if(!token.IsCancellationRequested){
                        State("Ouvindo");
                        await pointer.Idle(muted?"Pausado":"Ouvindo",token);
                    }
                }
            },Report,token);
            try{
                BreakAction.IsEnabled=false;
                while(!token.IsCancellationRequested){
                    string? line=await worker.StandardOutput.ReadLineAsync(token);
                    if(line==null){
                        token.ThrowIfCancellationRequested();
                        throw new InvalidOperationException("O microfone parou. Confira a entrada selecionada.");
                    }
                    if(line=="listening"){
                        Mute.IsEnabled=true;Mute.Content="Silenciar";
                        State("Ouvindo");
                        Status.Text="Chamada ativa · "+provider.Name;
                        Heard.Text="Pode falar.";
                        await pointer.Idle("Ouvindo",token);
                        continue;
                    }
                    if(line=="muted"){
                        Mute.Content="Retomar";Mute.IsEnabled=true;
                        State("Pausado");Meter.Value=0;
                        Heard.Text="Use Retomar para voltar a falar.";
                        if(!session.Executing)await pointer.Idle("Pausado",token);
                        continue;
                    }
                    if(muted)continue;
                    if(line.StartsWith("level ")){
                        Meter.Value=int.Parse(line.Split(' ')[1]);
                        continue;
                    }
                    if(line.StartsWith("partial\t")){Heard.Text=line[8..]+"…";continue;}
                    if(line is "start" or "resume"){Heard.Text="Ouvindo sua frase…";continue;}
                    if(line=="decoding"){Heard.Text="Interpretando…";continue;}
                    if(line is "overflow" or "overload" or "stale"){
                        Heard.Text="Parte do áudio não chegou a tempo. Repita o pedido.";
                        continue;
                    }
                    if(!line.StartsWith("final\t"))continue;
                    var decoded=line.Split('\t',4);
                    string speech=decoded[3].Trim();
                    if(speech.Length==0){Heard.Text="Não entendi bem. Pode repetir?";continue;}
                    Heard.Text=speech+"  ·  "+decoded[2]+" ms desde o início da pausa";
                    Prompt.Text=speech;
                    var words=VoicePlanner.Clean(speech);
                    if(words is "silenciar microfone" or "silencie o microfone" or "pausar microfone"){
                        ToggleMute(sender,e);
                        continue;
                    }
                    if(Conversation.Interrupt(words)){
                        InterruptTurn(sender,e);
                        continue;
                    }
                    if(VoicePlanner.Stop(speech)||words is "encerrar chamada" or "desligar microfone" or "encerre a chamada")break;
                    var correction=Conversation.Correct(speech);
                    if(correction!=speech){
                        InterruptTurn(sender,e);
                        if(correction.Length==0)continue;
                        speech=correction;
                    }
                    if(dialog!=null){
                        Heard.Text="Ação aguardando confirmação na tela. Diga cancelar para interromper.";
                        continue;
                    }
                    if(!session.Offer(speech))Report("Fila cheia. Termine ou cancele a ação atual.");
                    else if(session.Executing)State("Executando · pode continuar falando");
                }
            }finally{
                callWorker=null;
                StopWorker();
                session.Complete();
                dialog?.Hide();
                try{await consumer;}catch(OperationCanceledException){}
                finally{live=null;}
            }
        },call:true);
    }
}
