using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    readonly Task<List<(string Id,string Name)>> installed=Task.Run(Navigation.IndexApps);
    async Task<string> OpenApp(string name,CancellationToken token)
    {
        return await Task.Run(async ()=>await Navigation.ResumeApp(name,token)
            ?? await Navigation.OpenInstalled(name,installed,token),token);
    }

    async Task<string> BrowserAction(string? direction,string? search,CancellationToken token)
    {
        Via.Text="Navegador · Windows";Via.Visibility=Visibility.Visible;
        RefreshFocus();
        var context=current;
        var browser=await Task.Run(()=>Navigation.CurrentBrowser(context),token);
        if(search!=null && live==null){
            dialog=new Microsoft.UI.Xaml.Controls.ContentDialog{
                XamlRoot=Root.XamlRoot,Title="Pesquisar no Google?",
                Content="Em uma nova aba de "+(browser?.Title??"seu navegador padrão")+":\n"+search,
                PrimaryButtonText="Pesquisar",CloseButtonText="Cancelar",
                DefaultButton=Microsoft.UI.Xaml.Controls.ContentDialogButton.Close};
            Activate();
            using var dismiss=token.Register(()=>DispatcherQueue.TryEnqueue(()=>dialog?.Hide()));
            try{
                if(await dialog.ShowAsync()!=Microsoft.UI.Xaml.Controls.ContentDialogResult.Primary)
                    return "Interrompido. Pesquisa cancelada.";
            }finally{dialog=null;}
        }
        if(browser==null){
            if(direction is "previous" or "next")return "Não encontrei navegador aberto.";
            var name=VoicePlanner.AppRequest(NewConversation().Resolve("abra o navegador"));
            if(name==null)return "Não identifiquei o navegador padrão.";
            var result=await OpenApp(name,token);
            if(!result.StartsWith("Abri ") && !result.StartsWith("Retomei "))return result;
            browser=Navigation.CurrentBrowser(null);
            if(browser==null || browser.Handle!=Navigation.Foreground)return "Pausada · não confirmei o navegador.";
            if(search==null)return result;
        }
        var own=WinRT.Interop.WindowNative.GetWindowHandle(this);
        if(search!=null && live==null && Navigation.Foreground!=own && Navigation.Foreground!=browser.Handle)
            return "Pausada · o foco mudou.";
        return await Task.Run(async ()=>{
            await Navigation.Focus(browser,token);
            return direction is "previous" or "next"?await Navigation.MoveTab(browser,direction,token)
                :await Navigation.NewTab(browser,search,token);
        },token);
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
        if(live!=null && BrowserTab.ShowNumbers(words)){
            Via.Text="Alvos locais · Windows";Via.Visibility=Visibility.Visible;
            return await ShowNumbers(token);
        }
        if(words is "ocultar numeros" or "esconder numeros" or "esconda os numeros"){
            HideNumbers();return "Números ocultos.";
        }
        if(live!=null && BrowserTab.Number(words) is int n){
            var ownPanel=WinRT.Interop.WindowNative.GetWindowHandle(this);
            if(numberedTarget!=null && numberedTarget==current && Navigation.Foreground==ownPanel)
                await Task.Run(()=>Navigation.Focus(numberedTarget,token),token);
            var chosen=numberedTarget==current && badges?.IsCancellationRequested==false && n<=numbers.Count?numbers[n-1]:null;
            HideNumbers();
            if(chosen==null)return "A lista mudou ou expirou. Diga “mostrar números” novamente.";
            if(current?.Handle!=Navigation.Foreground)return "A página perdeu o foco. Peça os números de novo.";
            var label=VoicePlanner.Clean(chosen.Name);
            bool chatRow=chosen.Role==System.Windows.Automation.ControlType.DataItem;
            if(chatRow)label=LocalButton.ChatTitle(chosen.Name);
            return await ButtonRequest(label,true,token,chat:chatRow,hint:chosen)??"O alvo mudou.";
        }
        HideNumbers();
        if(BrowserTab.Relative(speech) is string move)return await BrowserAction(move,null,token);
        if(BrowserTab.Search(speech) is string search)return await BrowserAction(null,search,token);
        if(BrowserTab.Request(speech) is string title){
            Via.Text="Abas locais · Windows";Via.Visibility=Visibility.Visible;
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try{return await Task.Run(()=>Navigation.SelectBrowserTab(title,deadline.Token),deadline.Token).WaitAsync(deadline.Token);}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){return "Não consegui localizar a aba a tempo.";}
        }
        if(Follow.IsOn && BrowserTab.ClickTitle(speech) is string site){
            Via.Text="Abas visíveis · Windows";Via.Visibility=Visibility.Visible;
            var selection=await Task.Run(()=>Navigation.ClickVisibleTab(site,token),token);
            if(selection!=null)return selection;
            if(!words.EndsWith(site,StringComparison.Ordinal))return "Não confirmei a aba. Repita o nome completo.";
        }
        if(LocalButton.ChatRequest(speech) is string chat)
            return await ButtonRequest(chat,true,token,chat:true)??"Não identifiquei a conversa.";
        if(LocalButton.Fill(speech) is {} fill){
            var filled=await ButtonRequest(fill.Label,true,token,fill.Text);
            if(filled!=null)return filled;
        }
        if(LocalButton.Parse(speech) is {} button){
            var localButton=await ButtonRequest(button.Label,button.Click,token,alternate:LocalButton.AlternateLink(speech,button.Label));
            if(localButton!=null)return localButton;
            if(voiceGate?.CanShare(config,Follow.IsOn)!=true &&
                Regex.IsMatch(words,@"^(selecione|seleciona|selecionar|escolha|escolhe) "))
                return "Não localizei “"+button.Label+"” na janela em foco. Confira a janela e repita o título.";
        }
        if(words=="abra claude code")return "Não abro o terminal. Para usar o aplicativo, diga “abra o Claude”.";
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
        if(Navigation.Foreground==handle && previous!=null && words is "volte" or "avance" or "role para baixo" or "role para cima")
            await Task.Run(()=>Navigation.Focus(previous,token),token);
        var navigation=await Task.Run(async ()=>await Navigation.WindowCommand(speech,handle,previous,token)
            ?? await Navigation.Try(speech,token),token);
        if(navigation!=null){
            Via.Text="Navegação local · Windows";Via.Visibility=Visibility.Visible;
            return navigation;
        }
        if(VoicePlanner.AppRequest(speech) is string name){
            VoicePlanner.Check(new Step("open","Abrir",text:name),speech);
            Status.Text="Buscando "+name+" nos aplicativos do Windows…";
            Via.Text="Interface do Windows · aplicativo";
            Via.Visibility=Visibility.Visible;
            return await OpenApp(name,token);
        }
        async Task<string> WorkOnScreen(){
            if(config.Provider.Remote && voiceGate?.SharingPaused==true)
                return "Visão pausada para envio. Diga “Aldebaran, retomar compartilhamento” para voltar à configuração do painel.";
            if(!Follow.IsOn)return "Visão pausada. Diga “ativar visão”.";
            RefreshFocus();
            if(current==null)return "Traga a janela desejada para a frente e repita.";
            if(Regex.IsMatch(words,@"\b(nao|nunca|cancele|cancelar|evite)\b"))
                return "Pausada · reformule o pedido sem negação para eu agir.";
            bool type=Regex.IsMatch(words,@"\b(digite|digita|digitar|preencha|preenche|escreva|escreve|tecle|tecla|tab)\b");
            bool click=type || Regex.IsMatch(words,@"\b(clique|clica|clicar|aperte|toque|pressione|selecione|escolha|acesse|entre|role|rolar|desca|suba|arraste|arrastar)\b");
            return await Inspect(current,speech,config with{Screen=true,Mouse=click,Keyboard=type},token);
        }
        if(VoicePlanner.Visual(speech) || LocalButton.Parse(speech)!=null ||
            Regex.IsMatch(words,@"^(?:encontre|localize|verifique|escolha|identifique|confira|descreva)\b"))
            return await WorkOnScreen();
        var priorForeground=Navigation.Foreground;
        Status.Text= "Consultando · "+config.Provider.Name;
        var connector=new Connector(Http);
        Step step;
        using(var request=CancellationTokenSource.CreateLinkedTokenSource(token)){
            request.CancelAfter(TimeSpan.FromSeconds(config.Provider.ChatGPT?55:24));
            textPlan=request;
            try{step=await VoicePlanner.Plan(connector,config,speech,request.Token,context);}
            catch(OperationCanceledException) when(!token.IsCancellationRequested){
                return textPlan==null?"Interrompido · priorizei a navegação local.":"O modelo demorou para responder. Repita o pedido.";
            }finally{textPlan=null;}
        }
        token.ThrowIfCancellationRequested();
        Via.Text="Via "+(connector.Route??config.Provider.Name);
        Via.Visibility=Visibility.Visible;
        if(step.action=="answer") return step.message;
        if(step.action=="inspect"){
            if(priorForeground!=Navigation.Foreground)return "Pausada · o foco mudou durante o pedido.";
            return await WorkOnScreen();
        }
        Status.Text="Executando · "+step.text;
        if(step.action is "navigate" or "window" or "open"){
            var local=step.action=="open"?"abra "+step.text:step.text!;
            var result=await Task.Run(async ()=>await Navigation.WindowCommand(local,handle,previous,token)
                ?? await Navigation.Try(local,token),token);
            if(result!=null)return result;
            if(step.action=="open")return await OpenApp(step.text!,token);
            throw new InvalidDataException("Não encontrei a janela ou o controle pedido.");
        }
        if(step.action!="calculator")throw new InvalidDataException("Ação não reconhecida.");
        return await Task.Run(()=>CalculatorAction.Compute(step.text!,token),token);
    }

    CancellationTokenSource? textPlan;
    void PrioritizeNavigation(string command)
    {
        if(textPlan==null || live?.Waiting!=0)return;
        if(!BrowserTab.Immediate(command))return;
        var previous=textPlan;
        textPlan=null;
        previous.Cancel();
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
            if(muted){voiceGate?.ResetChoice();live?.Interrupt();visionRequest?.Cancel();dialog?.Hide();ResetVision();}
        }catch(IOException){StopNow();}
    }
    void InterruptTurn(object sender,RoutedEventArgs e)
    {
        HideNumbers();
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
        nint destination=0;
        var replies=new List<string>();
        foreach(var clause in Conversation.Split(speech)){
            token.ThrowIfCancellationRequested();
            var request=memory.Resolve(clause);
            if(LocalButton.Parse(request)!=null && replies.Count>0 && replies[^1].StartsWith("Aba selecionada"))
                await Task.Delay(120,token);
            if(destination!=0 && Navigation.Foreground!=destination){
                replies.Add("Pausada · a janela escolhida perdeu o foco.");
                break;
            }
            var result=await VoiceTurn(request,cfg,token,memory.Context);
            token.ThrowIfCancellationRequested();
            destination=0;
            if(result.StartsWith("Aba selecionada") || result.StartsWith("Janela selecionada") ||
                result.StartsWith("Retomei ") || result.StartsWith("Abri ")){
                destination=Navigation.Foreground;
                RefreshFocus(); // Keep the confirmed target even before the next focus timer tick.
                ProgressJob("Conferido · "+result);
            }
            memory.Remember(request,result);
            replies.Add(result);
            if(live!=null)LiveResult.Text=string.Join("\n",replies);
            if(result.StartsWith("Solicitei") || result.EndsWith('?') || Regex.IsMatch(result,@"^(Pausada|Não |Encontrei |Clique cancelado|A janela |Ative a visão|Ação |Interrompido|Visão pausada|O modelo demorou|Traga a janela)"))break;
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
            var gate=voiceGate=new VoiceGate();RefreshSharing();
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
            void Report(string text){
                Result.Text=LiveResult.Text=text;
                if(!session.Executing || session.Waiting==0)State("Ouvindo");
            }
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
                    bool wasPaused=gate.SharingPaused;
                    var decision=gate.Accept(speech,WakeName.IsChecked==true,Environment.TickCount64);
                    if(!wasPaused && gate.SharingPaused){
                        session.Interrupt();visionRequest?.Cancel();dialog?.Hide();
                        VisionNotice.Text="Somente visão local · compartilhamento pausado nesta chamada.";
                    }else if(wasPaused && !gate.SharingPaused)RefreshSharing();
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
                    PrioritizeNavigation(speech);
                    if(!session.Offer(speech))Report("Fila cheia. Termine ou cancele a ação atual.");
                    else if(session.Executing)State("Executando · pode continuar falando");
                }
            }finally{
                voiceGate=null;RefreshSharing();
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
