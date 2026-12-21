using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    readonly Task<List<(string Id,string Name)>> installed=Task.Run(IndexApps);
    static List<(string Id,string Name)> IndexApps()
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
    async Task<string> OpenInstalled(string name,CancellationToken token)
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
        if(BrowserTab.Request(speech) is string title){
            Via.Text="Abas locais · Windows";Via.Visibility=Visibility.Visible;
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try{return await Task.Run(()=>Navigation.SelectBrowserTab(title,deadline.Token),deadline.Token).WaitAsync(deadline.Token);}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){return "Não consegui localizar a aba a tempo.";}
        }
        if(LocalButton.Parse(speech) is {} button)
            return await ButtonRequest(button.Label,button.Click,token);
        if(words=="abra claude code"){
            if(!File.Exists(AppCommands.ClaudePath))return "Não encontrei o Claude Code em .local\\bin.";
            token.ThrowIfCancellationRequested();
            Via.Text="Claude Code · abertura local";Via.Visibility=Visibility.Visible;
            using var process=Process.Start(new ProcessStartInfo(AppCommands.ClaudePath){
                UseShellExecute=true,WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            });
            return "Solicitei a abertura do Claude Code.";
        }
        if(words is "listar aplicativos" or "liste os aplicativos" or "quais aplicativos estao instalados"){
            var apps=await installed.WaitAsync(token);
            return string.Join(", ",apps.Select(a=>a.Name).Distinct().Order());
        }
        if(words is "quais janelas estao abertas" or "liste as janelas" or "o que esta aberto")
            return string.Join(" · ",await Task.Run(()=>WindowDesktop.List().Select(w=>w.Title).Take(12).ToArray(),token));
        if(words is "qual janela esta aberta" or "onde estou" or "qual a janela atual" or "qual aplicativo esta aberto" or "leia a tela" or "leia o texto da tela" or "o que esta escrito na tela"){
            RefreshFocus();
            if(!Follow.IsOn || current==null)return "Ative a visão e selecione uma janela.";
            Via.Text="Visão local · Windows";Via.Visibility=Visibility.Visible;
            if(!words.Contains("tela"))return "Janela em foco · "+current.Title;
            return await LocalText(current,token);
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
            var resumed=await Task.Run(()=>Navigation.ResumeApp(name,token),token);
            if(resumed!=null)return resumed;
            var before=Navigation.Foreground;
            var result=await Task.Run(()=>OpenInstalled(name,token),token);
            for(int i=0;i<15 && Navigation.Foreground==before;i++)
                await Task.Delay(40,token);
            await Task.Run(()=>Navigation.PointToActive(token),token);
            return result;
        }
        if(VoicePlanner.Visual(speech)){
            if(config.Provider.Remote && voiceGate?.SharingPaused==true)
                return "Visão pausada para envio. Diga “Aldebaran, retomar compartilhamento” para voltar a receber pedidos.";
            if(!Follow.IsOn)return "Visão pausada. Diga “ativar visão”.";
            RefreshFocus();
            if(current==null)return "Traga a janela desejada para a frente e repita.";
            bool type=Regex.IsMatch(words,@"\b(digite|preencha|escreva|tecle|tecla|tab)\b");
            bool click=type || Regex.IsMatch(words,@"\b(clique|clica|toque|pressione|selecione|role|rolar|desca|suba|arraste|arrastar)\b");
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
            if(muted){voiceGate?.ResetChoice();visionRequest?.Cancel();ResetVision();}
        }catch(IOException){StopNow();}
    }
    void InterruptTurn(object sender,RoutedEventArgs e)
    {
        voiceGate?.ResetChoice();
        live?.Interrupt();
        dialog?.Hide();
        LiveResult.Text="Ação cancelada. Continuo ouvindo.";
    }

    static Conversation NewConversation()
    {
        try{
            using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
            return new Conversation(WindowIntent.BrowserFor(key?.GetValue("ProgId") as string));
        }catch(Exception error) when(error is UnauthorizedAccessException or IOException or System.Security.SecurityException){
            return new Conversation();
        }
    }

    async Task<string> ExecuteRequest(string speech,Config cfg,Conversation memory,CancellationToken token)
    {
        if(live!=null && Regex.IsMatch(VoicePlanner.Clean(speech),@"^(quando eu (disser|falar) |listar atalhos de voz|esquecer atalhos de voz)")){
            var apps=await installed.WaitAsync(token);
            if(memory.TryTeach(speech,apps.Select(a=>a.Name),out var reply)){
                Via.Text="Atalhos locais";Via.Visibility=Visibility.Visible;
                return reply;
            }
        }
        var replies=new List<string>();
        foreach(var clause in Conversation.Split(speech)){
            token.ThrowIfCancellationRequested();
            var request=memory.Resolve(clause);
            if(LocalButton.Parse(request)!=null && replies.Count>0 && replies[^1].StartsWith("Aba selecionada"))
                await Task.Delay(120,token);
            var result=await VoiceTurn(request,cfg,token,memory.Context);
            token.ThrowIfCancellationRequested();
            if(result.StartsWith("Aba selecionada") || result.StartsWith("Janela selecionada"))
                ProgressJob("Conferido · "+result);
            memory.Remember(request,result);
            replies.Add(result);
            if(live!=null)LiveResult.Text=string.Join("\n",replies);
            if(result.EndsWith('?') || Regex.IsMatch(result,@"^(Pausada|Não |Encontrei |Clique cancelado|A janela |Ative a visão|Ação |Interrompido|Visão pausada|O modelo demorou|Traga a janela)"))break;
        }
        return string.Join("\n",replies);
    }

    VoiceGate? voiceGate;
    Process? prepared;
    string preparedEngine="";
    string EngineId=>Recognizer.SelectedIndex==1?"whisper":"auto";
    Process StartEngine(bool prepare){
        var info=WhisperInfo();
        info.RedirectStandardInput=true;
        info.ArgumentList.Add("--call");
        if(prepare)info.ArgumentList.Add("--prepare");
        info.Environment["ALDEBARAN_ASR"]=EngineId;
        return Process.Start(info)!;
    }
    void DropPrepared(){
        var p=prepared;prepared=null;
        if(p==null)return;
        try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){}
        p.Dispose();
    }
    async void PrepareVoice(object sender,RoutedEventArgs e){
        if(prepared!=null){DropPrepared();PrepareButton.Content="Preparar voz sem microfone";return;}
        PrepareButton.IsEnabled=VoiceButton.IsEnabled=false;
        PrepareButton.Content="Preparando…";
        var clock=Stopwatch.StartNew();
        Process? p=null;
        try{
            preparedEngine=EngineId;
            p=prepared=StartEngine(true);
            var line=await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60));
            if(line!="prepared" || EngineId!=preparedEngine)throw new InvalidOperationException();
            PrepareButton.Content=$"Voz pronta em {clock.Elapsed.TotalSeconds:0.0} s · liberar memória";
        }catch{
            if(prepared==p)DropPrepared();
            PrepareButton.Content="Preparar voz sem microfone";
            Status.Text="Preparação indisponível. Inicie a chamada normalmente.";
        }finally{PrepareButton.IsEnabled=VoiceButton.IsEnabled=true;}
    }
    Process TakeEngine(){
        var p=prepared;
        if(p==null || p.HasExited || preparedEngine!=EngineId){
            DropPrepared();
            PrepareButton.Content="Preparar voz sem microfone";
            return StartEngine(false);
        }
        prepared=null;
        PrepareButton.Content="Preparar voz sem microfone";
        try{p.StandardInput.WriteLine("start "+(Microphones.SelectedItem is AudioDevice mic?mic.Id:-1));return p;}
        catch{p.Dispose();throw;}
    }

    async void HandsFree(object sender,RoutedEventArgs e)
    {
        if(running!=null) return;
        var startup=Stopwatch.StartNew();
        var provider=(Provider)Motor.SelectedItem;
        var model=provider.Router && Model.Text.Trim()=="auto"?"auto:fast":Model.Text.Trim();
        var cfg=new Config(provider,model,provider.GetKey(Key.Password),true,false,false,false,SelectedProfile);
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
            string recognizer="Local";
            using var worker=TakeEngine();
            var gate=voiceGate=new VoiceGate();
            long modelReady=0;
            callWorker=worker;muted=false;
            _=SupplyVocabulary(worker,token);
            void StopWorker(){
                try{if(!worker.HasExited)worker.Kill(true);}catch(InvalidOperationException){}
            }
            using var reg=token.Register(StopWorker);
            int silentFrames=0;
            bool heardVoice=false;
            var memory=NewConversation();
            var session=live=new CallSession();
            session.Queued+=Enqueued;
            session.Discarded+=Discarded;
            void Report(string text){Result.Text=LiveResult.Text=text;}
            void State(string detail){
                CallState.Text=recognizer+" · "+(muted?"Microfone pausado":"● Microfone ativo · "+detail)+(session.Waiting>0?$" · {session.Waiting} na fila":"");
            }
            var consumer=session.Consume(async (speech,turn)=>{
                var work=Stopwatch.StartNew();
                State("Executando · pode continuar falando");
                Status.Text="Interpretando pedido…";
                BreakAction.IsEnabled=true;
                await pointer.Idle("Executando",turn);
                Via.Visibility=Visibility.Collapsed;
                try{
                    var response=await Track(speech,()=>ExecuteRequest(speech,cfg,memory,turn));
                    turn.ThrowIfCancellationRequested();
                    Report(response);
                    Status.Text=$"Fila {session.QueueMs} ms · Ação em {work.Elapsed.TotalSeconds:0.0} s · "+(Via.Visibility==Visibility.Visible?Via.Text:provider.Name);
                }catch(Exception) when(!turn.IsCancellationRequested){
                    Status.Text=$"Pedido interrompido após {work.Elapsed.TotalSeconds:0.0} s · confira o resultado";
                    throw;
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
                    if(line.StartsWith("asr ")){recognizer=line[4..];modelReady=startup.ElapsedMilliseconds;continue;}
                    if(line.StartsWith("asr-fallback ")){Heard.Text="Parakeet indisponível. Carregando Whisper…";continue;}
                    if(line=="listening"){
                        Mute.IsEnabled=true;Mute.Content="Silenciar";
                        State("Ouvindo");
                        Status.Text="Chamada ativa · "+provider.Name;
                        if(startup.IsRunning){
                            startup.Stop();
                            Latency.Text=$"Início até motor {modelReady} ms · entrada {startup.ElapsedMilliseconds-modelReady} ms · total {startup.ElapsedMilliseconds} ms";
                        }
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
                        silentFrames=Meter.Value==0?silentFrames+1:0;
                        if(!heardVoice && silentFrames==160 && !session.Executing)
                            Heard.Text="Sem sinal perceptível. Se estiver falando, encerre e escolha outro microfone.";
                        if(silentFrames==0 && Heard.Text.StartsWith("Sem sinal perceptível"))Heard.Text="Pode falar.";
                        continue;
                    }
                    if(WakeName.IsChecked==true && line.StartsWith("partial"))continue;
                    if(line.StartsWith("partial\t")){Heard.Text=line[8..]+"…";continue;}
                    if(line is "start" or "resume"){heardVoice=true;Heard.Text="Ouvindo sua frase…";continue;}
                    if(line=="decoding"){Heard.Text="Interpretando…";continue;}
                    if(line is "overflow" or "overload" or "stale"){
                        Heard.Text="Parte do áudio não chegou a tempo. Repita o pedido.";
                        continue;
                    }
                    if(!line.StartsWith("final\t"))continue;
                    var decoded=line.Split('\t',4);
                    string speech=decoded[3].Trim();
                    if(speech.Length==0){
                        Heard.Text=$"Ouvi sua fala, mas não reconheci o pedido · {decoded[2]} ms. Pode repetir?";
                        continue;
                    }
                    Heard.Text=speech+"  ·  "+decoded[2]+" ms desde o início da pausa";
                    var route=Stopwatch.StartNew();
                    var decision=gate.Accept(speech,WakeName.IsChecked==true,Environment.TickCount64);
                    if(decision.Command==null){
                        Heard.Text=decision.Feedback;
                        if(WakeName.IsChecked==true && decision.Feedback.StartsWith("Quis dizer"))Heard.Text+=" Use “Aldebaran, confirmar Brave”.";
                        continue;
                    }
                    speech=decision.Command;
                    if(decision.Feedback.Length>0)Heard.Text+=" · "+decision.Feedback;
                    Latency.Text=$"Decodificação {decoded[1]} ms · pausa até final {decoded[2]} ms · filtro {route.ElapsedMilliseconds} ms";
                    Prompt.Text=speech;
                    var words=VoicePlanner.Clean(speech);
                    if(WindowIntent.Filler(words)){Heard.Text="Ouvindo…";continue;}
                    if(words is "silenciar microfone" or "silencie o microfone" or "pausar microfone"){
                        ToggleMute(sender,e);
                        continue;
                    }
                    if(words is "retomar tarefa" or "retome a tarefa"){
                        RestoreJob(sender,e);
                        LiveResult.Text="Confira a tarefa no editor antes de adicionar.";
                        continue;
                    }
                    if(Conversation.Interrupt(words)){
                        InterruptTurn(sender,e);
                        continue;
                    }
                    if(VoicePlanner.Stop(Conversation.ControlWords(words))||Conversation.ControlWords(words) is "encerrar chamada" or "desligar microfone" or "encerre a chamada")break;
                    var correction=Conversation.Correct(speech);
                    bool turnCorrection=correction!=speech;
                    if(turnCorrection){
                        InterruptTurn(sender,e);
                        if(correction.Length==0)continue;
                        speech=correction;
                    }
                    if(dialog!=null && !turnCorrection){
                        Heard.Text="Ação aguardando confirmação na tela. Diga cancelar para interromper.";
                        continue;
                    }
                    if(!session.Offer(speech))Report("Fila cheia. Termine ou cancele a ação atual.");
                    else if(session.Executing)State("Executando · pode continuar falando");
                }
            }finally{
                voiceGate=null;
                callWorker=null;
                ResetVision();
                StopWorker();
                session.Complete();
                dialog?.Hide();
                try{await consumer;}catch(OperationCanceledException){}
                finally{live=null;}
            }
        },call:true);
    }
}
