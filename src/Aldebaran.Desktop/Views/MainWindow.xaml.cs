using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Diagnostics;
using System.Text;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow : Window
{
    static readonly HttpClient Http=new(new HttpClientHandler {AllowAutoRedirect=false});
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(60)};
    CancellationTokenSource? running;
    ContentDialog? dialog;
    public MainWindow()
    {
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory,"mouse.ico"));
        focusTimer.Tick+=(_,_)=>RefreshFocus();
        Root.Loaded+=(_,_)=>{RefreshFocus();focusTimer.Start();LoadMicrophones();};
        AppWindow.Resize(new(745,830));
        Profiles.Items.Add("Conta principal");
        for(int i=1;Directory.Exists(ChatGptClient.Home(i));i++)Profiles.Items.Add($"Conta {i+1}");
        RestoreSettings();
        InitJobs();
        timer.Tick+=(_,_)=>{
            if(WindowDesktop.GetAsyncKeyState(27)<0 || running?.IsCancellationRequested==true) StopNow();
        };
        Closed+=(_,_)=>{DropPrepared();SaveSettings();focusTimer.Stop();StopNow();};
        if(Environment.GetCommandLineArgs().Contains("--voz"))
            Root.Loaded+=StartVoiceOnce;
    }
    void StartVoiceOnce(object sender,RoutedEventArgs e)
    {
        Root.Loaded-=StartVoiceOnce;
        HandsFree(sender,e);
    }
    void Strategy(object sender,RoutedEventArgs e)=>Model.Text=(string)((Button)sender).Tag;
    void ChooseGpt(object sender,SelectionChangedEventArgs e){
        if(GptChoices.SelectedItem is string model) Model.Text=model;
    }
    async void ConnectAccount(object sender,RoutedEventArgs e){
        await Busy(async token=>{
            AccountStatus.Text="Verificando login…";
            Status.Text="Se solicitado, entre no ChatGPT pelo navegador.";
            ++profileQuery;
            await ChatGptClient.Login(token,SelectedProfile);
            RefreshModels();
            AccountStatus.Text="Conta conectada";
        });
    }
    async void SwitchMotor(object sender,SelectionChangedEventArgs e)
    {
        if(Motor.SelectedItem is not Provider p) return;
        LoadProvider(p);
        ResetCatalog();

        Key.PlaceholderText=p.GetKey("").Length>0?"Chave do Windows detectada · deixe em branco para usar":"Cole a chave deste serviço";
        Strategies.Visibility=p.Router?Visibility.Visible:Visibility.Collapsed;
        VoiceNotice.Text=(p.Remote?"Texto e transcrição podem ser enviados ao "+p.Name+". ":"Servidor local. ")+
            "A escuta continua com a janela minimizada. Silenciar pausa o microfone. Esc encerra a chamada.";
        Via.Visibility=Visibility.Collapsed;
        Account.Visibility=GptChoices.Visibility=p.ChatGPT?Visibility.Visible:Visibility.Collapsed;
        Model.Visibility=p.ChatGPT?Visibility.Collapsed:Visibility.Visible;
        CloudDetails.Visibility=Cloud.Visibility=p.Remote && !p.ChatGPT?Visibility.Visible:Visibility.Collapsed;
        External.Visibility=Visibility.Collapsed;
        External.IsChecked=false;
        Screen.IsOn=false;
        Status.Text=p.Name+" · "+Model.Text+" · Mouse livre";
        Result.Text="Diga “Liste as janelas”, “Vá para a aba GitHub” ou “Clique no botão Salvar”. Confira o alvo antes de confirmar.";
        if(p.ChatGPT){
            await CheckProfile();
        }
    }
    void Refresh(object sender,RoutedEventArgs e)=>WindowsList.ItemsSource=WindowDesktop.List().ToList();
    void ToggleScreen(object sender,RoutedEventArgs e)
    {
        Tools.Visibility=Screen.IsOn?Visibility.Visible:Visibility.Collapsed;
        External.Visibility=Screen.IsOn && Motor.SelectedItem is Provider { Remote:true }?Visibility.Visible:Visibility.Collapsed;
        Mouse.IsChecked=Keyboard.IsChecked=false;
        if(Screen.IsOn) Refresh(sender,e);
    }
    void StopNow(){running?.Cancel();dialog?.Hide();}
    void Cancel(object sender,RoutedEventArgs e)=>StopNow();

    async Task Busy(Func<CancellationToken,Task> work,bool reset=true,bool call=false)
    {
        if(running!=null) return;
        using var cts=new CancellationTokenSource();
        if(!call)cts.CancelAfter(TimeSpan.FromMinutes(3));
        running=cts;
        Settings.IsEnabled=false;
        Stop.IsEnabled=true;
        if(call){
            LiveEntry.Visibility=Visibility.Visible;
            Stop.Content="Encerrar · Esc";
            BreakAction.Visibility=LiveResult.Visibility=CallState.Visibility=Mute.Visibility=Visibility.Visible;
            Mute.Content="Silenciar";Mute.IsEnabled=false;
            LiveResult.Text="";
            CallState.Text="Preparando chamada…";
        }
        timer.Start();
        try{
            await work(cts.Token);
            Status.Text="Pronto · Microfone desligado";
        }
        catch(OperationCanceledException){Status.Text=call?"Chamada encerrada · Microfone desligado":"Interrompido ou tempo esgotado. Confira a janela.";}
        catch(HttpRequestException){Status.Text="Falha de conexão. Confira o servidor e o modelo.";}
        catch(Exception ex){Status.Text=ex is InvalidOperationException or InvalidDataException ? ex.Message : "Falha na operação ou resposta inválida do modelo.";}
        finally{
            timer.Stop();
            Meter.Visibility=Heard.Visibility=Visibility.Collapsed;
            BreakAction.Visibility=LiveResult.Visibility=CallState.Visibility=Mute.Visibility=Visibility.Collapsed;
            LiveEntry.Visibility=Visibility.Collapsed;
            Stop.Content="Parar   Esc";
            running=null;
            Settings.IsEnabled=true;
            Stop.IsEnabled=false;
            if(reset){
                Screen.IsOn=false;
                External.IsChecked=false;
            }
        }
    }
    async void Run(object sender,RoutedEventArgs e)
    {
        var target=WindowsList.SelectedItem as Target;
        if(Screen.IsOn && target==null){Status.Text="Selecione uma janela.";return;}
        if(string.IsNullOrWhiteSpace(Prompt.Text)){Status.Text="Escreva um pedido.";return;}
        var provider=(Provider)Motor.SelectedItem;
        var c=new Config(provider,Model.Text.Trim(),provider.GetKey(Key.Password),!Screen.IsOn || External.IsChecked==true,
            Screen.IsOn,Mouse.IsChecked==true,Keyboard.IsChecked==true,SelectedProfile);
        Result.Text="";
        Via.Visibility=Visibility.Collapsed;
        await Busy(async token=>{
            using var pointer=AgentPointer.Start(token);
            await pointer.Idle("Executando",token);
            if(!c.Screen){
                Result.Text=await Track(Prompt.Text,()=>ExecuteRequest(Prompt.Text,c,NewConversation(),token));
                return;
            }
            SecuritySupervisor.Check(c);
            if(!Follow.IsOn)throw new InvalidOperationException("A visão está pausada.");
            Result.Text=await Track(Prompt.Text,()=>Inspect(target!,Prompt.Text,c,token));
        });
    }
    async Task<bool> Confirm(Step s,Core.Frame f,Target target,CancellationToken token)
    {
        Activate();
        using var source=new MemoryStream(Convert.FromBase64String(f.Jpeg));
        using var bmp=new System.Drawing.Bitmap(source);
        if(s.action is "click" or "mark" or "drag"){
            using var g=System.Drawing.Graphics.FromImage(bmp);
            using var pen=new System.Drawing.Pen(System.Drawing.Color.Red,4);
            if(s.action=="drag"){
                pen.EndCap=System.Drawing.Drawing2D.LineCap.ArrowAnchor;
                g.DrawLine(pen,s.x!.Value,s.y!.Value,s.x2!.Value,s.y2!.Value);
            }
            g.DrawEllipse(pen,s.x!.Value-16,s.y!.Value-16,32,32);
        }
        using var stream=new MemoryStream();
        bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
        stream.Position=0;
        var image=new BitmapImage();
        await image.SetSourceAsync(stream.AsRandomAccessStream());
        var panel=new StackPanel{Spacing=10};
        void Line(string text)=>panel.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap});
        Line(target.Title);
        panel.Children.Add(new Image{Source=image,MaxHeight=250});
        Line(s.action switch{
            "drag"=>"Arrastar o mouse na direção da seta. O efeito pode ser parcial se você interromper.",
            "key"=>"Pressionar "+s.text+" no controle em foco",
            "mark"=>"Destacar o ponto indicado por três segundos, sem clicar",
            "scroll"=>s.text=="down"?"Rolar para baixo":"Rolar para cima",
            _=>s.action=="click"?$"Clicar no círculo vermelho ({s.x}, {s.y})":$"Preencher o campo vazio selecionado pelo agente:\n«{s.text}»"});
        Line("Proposta · "+s.message);
        token.ThrowIfCancellationRequested();
        dialog=new ContentDialog{XamlRoot=Root.XamlRoot,Title="Autorizar este passo?",Content=new ScrollViewer{Content=panel,MaxHeight=420},
            PrimaryButtonText="Permitir uma vez",CloseButtonText="Parar",DefaultButton=ContentDialogButton.Close};
        using var dismiss=token.Register(()=>DispatcherQueue.TryEnqueue(()=>dialog?.Hide()));
        try{return await dialog.ShowAsync()==ContentDialogResult.Primary;}
        finally{dialog=null;}
    }
    async void Dictate(object sender,RoutedEventArgs e)
    {
        await Busy(async token=>{Prompt.Text=(Prompt.Text+" "+await Listen(token)).Trim();},false);
    }
    public sealed record AudioDevice(int Id,string Label);
    async void LoadMicrophones()
    {
        try{
            var info=WhisperInfo();
            info.ArgumentList.Add("--devices");
            using var p=Process.Start(info)!;
            var json=await p.StandardOutput.ReadToEndAsync();
            var devices=System.Text.Json.JsonSerializer.Deserialize<List<AudioDevice>>(json)??new();
            devices.Insert(0,new AudioDevice(-1,"Automático · microfone padrão do Windows"));
            Microphones.ItemsSource=devices;
            Microphones.SelectedItem=devices.FirstOrDefault(x=>x.Id==prefs.MicrophoneId && x.Label==prefs.Microphone)
                ??devices.FirstOrDefault(x=>x.Label==prefs.Microphone)??devices[0];
        } catch { Microphones.PlaceholderText="Usando microfone padrão"; }
    }
    ProcessStartInfo WhisperInfo()
    {
            var paths=RuntimePaths();
            var python=Environment.GetEnvironmentVariable("ALDEBARAN_PYTHON") ?? paths.GetValueOrDefault("python") ??
                Path.Combine(AppContext.BaseDirectory,@"venv\Scripts\python.exe");
            if(!File.Exists(python)) throw new InvalidOperationException("Configure ALDEBARAN_PYTHON para o ambiente Whisper.");
            var info=new ProcessStartInfo(python){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            if(paths.TryGetValue("modules",out var modules))info.Environment["PYTHONPATH"]=modules;
            if(paths.TryGetValue("model",out var model) && !info.Environment.ContainsKey("ALDEBARAN_PARAKEET"))
                info.Environment["ALDEBARAN_PARAKEET"]=model;
            info.ArgumentList.Add("-B");
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"voice.py"));
            info.Environment["PYTHONIOENCODING"]="utf-8";
            info.Environment["HF_HUB_OFFLINE"]="1";
            if(Microphones.SelectedItem is AudioDevice dev)info.Environment["ALDEBARAN_MIC"]=dev.Id.ToString();
            return info;
    }
    async Task<string> Listen(CancellationToken token)
    {
            var info=WhisperInfo();
            Status.Text="Carregando Whisper local…";
            using var p=Process.Start(info)!;
            using var reg=token.Register(()=>{try{if(!p.HasExited)p.Kill(true);}catch(InvalidOperationException){}});
            if(await p.StandardOutput.ReadLineAsync(token)!="ready") throw new InvalidOperationException("Whisper indisponível.");
            Status.Text="Fale agora · 8 segundos de gravação local";
            var speech=await p.StandardOutput.ReadToEndAsync(token);
            await p.WaitForExitAsync(token);
            token.ThrowIfCancellationRequested();
            if(p.ExitCode!=0 || string.IsNullOrWhiteSpace(speech)) throw new InvalidOperationException("Sem fala reconhecida. Confira o microfone.");
            return speech.Trim();
    }
}

