using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    static string PrefPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Aldebaran","settings.json");
    readonly Preferences prefs=Preferences.Load(PrefPath);
    readonly DispatcherTimer saveTimer=new(){Interval=TimeSpan.FromMilliseconds(350)};
    bool ready;
    bool loadingMotor;
    string? lastProvider;

    void RestoreSettings()
    {
        WakeName.IsChecked=prefs.WakeName;
        WakeName.Click+=(_,_)=>Changed();
        Follow.IsOn=prefs.Follow;
        Recognizer.SelectedIndex=prefs.Recognizer=="Whisper"?1:0;
        Profiles.SelectedIndex=prefs.Profile>=0 && prefs.Profile<Profiles.Items.Count?prefs.Profile:0;
        Motor.ItemsSource=Provider.All;
        Motor.SelectedItem=Provider.All.FirstOrDefault(p=>p.Name==prefs.Motor)??Provider.All[0];
        saveTimer.Tick+=(_,_)=>SaveSettings();
        Follow.Toggled+=(_,_)=>Changed();
        Recognizer.SelectionChanged+=(_,_)=>{DropPrepared(); PrepareButton.Content="Preparar voz sem microfone"; Changed();};
        DirectVision.Click+=(_,_)=>{
            if(voiceGate!=null)voiceGate.ShareVisualRequests=DirectVision.IsChecked==true;
            if(DirectVision.IsChecked!=true)visionRequest?.Cancel();
            RefreshSharing();
        };
        Profiles.SelectionChanged+=(_,_)=>{RefreshSharing();Changed();};
        RefreshSharing();
        Microphones.SelectionChanged+=(_,_)=>Changed();
        Key.PasswordChanged+=(_,_)=>Changed();
        KeepKey.Click+=(_,_)=>SaveSettings();
        Model.TextChanged+=(_,_)=>Changed();
        ready=true;
        Changed();
    }

    void RefreshSharing()
    {
        var gpt=Motor.SelectedItem is Provider provider && provider.ChatGPT;
        DirectVision.Visibility=gpt && voiceGate!=null?Visibility.Visible:Visibility.Collapsed;
        DirectVision.IsChecked=gpt && voiceGate?.ShareVisualRequests==true;
        VisionNotice.Text=DirectVision.IsChecked==true?
            "Na chamada, o ChatGPT recebe imagem, texto e controles da janela em foco em pedidos visuais. Diga “pausar compartilhamento”.":
            "Prévia local. Envio remoto de imagens sob confirmação.";
    }

    void Changed()
    {
        if(!ready || loadingMotor)return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    void CaptureProvider()
    {
        if(lastProvider==null)return;
        prefs.Models[lastProvider]=Model.Text.Trim();
        if(KeepKey.IsChecked==true && Key.Password.Length>0){
            var bytes=Encoding.UTF8.GetBytes(Key.Password);
            try{
                prefs.ProtectedKeys[lastProvider]=Convert.ToBase64String(ProtectedData.Protect(bytes,
                    Encoding.UTF8.GetBytes(lastProvider),DataProtectionScope.CurrentUser));
            }finally{CryptographicOperations.ZeroMemory(bytes);}
        }else prefs.ProtectedKeys.Remove(lastProvider);
    }

    void SaveSettings()
    {
        saveTimer.Stop();
        if(!ready || loadingMotor || Motor.SelectedItem is not Provider p)return;
        try{
            CaptureProvider();
            prefs.Motor=p.Name;
            prefs.Profile=SelectedProfile;
            prefs.WakeName=WakeName.IsChecked==true;
            prefs.Follow=Follow.IsOn;
            prefs.Recognizer=Recognizer.SelectedIndex==1?"Whisper":"Parakeet";
            if(Microphones.SelectedItem is AudioDevice mic){
                prefs.Microphone=mic.Label;
                prefs.MicrophoneId=mic.Id;
            }
            prefs.Save(PrefPath);
            Saved.Text="Preferências salvas";
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or CryptographicException){
            Saved.Text="Falha ao salvar preferências";
        }
    }

    void LoadProvider(Provider p)
    {
        loadingMotor=true;
        try{
            if(ready && lastProvider!=p.Name)CaptureProvider();
            lastProvider=p.Name;
            var model=prefs.Models.GetValueOrDefault(p.Name);
            if(p.ChatGPT && model!=null && GptChoices.Items.Contains(model))GptChoices.SelectedItem=model;
            Model.Text=p.ChatGPT?(string?)GptChoices.SelectedItem??"padrão":model??p.Example;
            Key.Password="";
            KeepKey.IsChecked=false;
            if(prefs.ProtectedKeys.TryGetValue(p.Name,out var encrypted)){
                var bytes=ProtectedData.Unprotect(Convert.FromBase64String(encrypted),Encoding.UTF8.GetBytes(p.Name),DataProtectionScope.CurrentUser);
                try{Key.Password=Encoding.UTF8.GetString(bytes);KeepKey.IsChecked=true;}
                finally{CryptographicOperations.ZeroMemory(bytes);}
            }
        }catch(Exception e) when(e is FormatException or CryptographicException){
            lastProvider=p.Name;
            Key.Password="";
            KeepKey.IsChecked=false;
            Saved.Text="Informe a chave novamente";
        }finally{loadingMotor=false;RefreshSharing();}
        Changed();
    }

    static Dictionary<string,string> RuntimePaths()
    {
        var path=Path.Combine(AppContext.BaseDirectory,"runtime.local.json");
        return File.Exists(path)?JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(path))??new():new();
    }
}
