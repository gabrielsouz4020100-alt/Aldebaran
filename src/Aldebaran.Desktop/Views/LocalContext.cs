using System.Diagnostics;
using System.Text.RegularExpressions;
using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    // The preview and recognized text stay in memory for the current target only.
    byte[]? lastImage;
    long lastOcr;
    int epoch;
    bool observing;
    long nextRead,observedAt;
    string visibleText="";
    void ResetVision(){
        HideNumbers();
        epoch++;
        lastImage=null;lastOcr=0;
        nextRead=observedAt=0;
        visibleText="";
        if(LocalState!=null)LocalState.Visibility=Visibility.Collapsed;
        if(LivePreview!=null){LivePreview.Source=null;LivePreview.Visibility=Visibility.Collapsed;}
    }

    async Task SupplyVocabulary(Process worker,CancellationToken token){
        try{
            var apps=await installed.WaitAsync(token);
            var names=apps.Select(a=>a.Name).Distinct().Where(n=>Regex.IsMatch(n,@"\A[\p{L}\d .+-]{2,32}\z")).ToArray();
            string previous="";
            while(!token.IsCancellationRequested && callWorker==worker && !worker.HasExited){
                var titles=await Task.Run(()=>WindowDesktop.List().Select(w=>VoicePlanner.Clean(w.Title)).ToArray(),token);
                if(callWorker!=worker || token.IsCancellationRequested)return;
                var focus=VoicePlanner.Clean(current?.Title??"");
                var ranked=names.OrderByDescending(n=>{
                    var key=VoicePlanner.Clean(n);
                    if(Follow.IsOn && !muted && focus.Contains(key))return 3;
                    if(Follow.IsOn && !muted && titles.Any(t=>t.Contains(key)))return 2;
                    return key is "chatgpt" or "brave" or "calculadora" or "bloco de notas" or "google chrome" or "microsoft edge"?1:0;
                });
                var hint="WhatsApp, "+string.Join(", ",ranked.Take(10));
                if(hint!=previous){
                    await worker.StandardInput.WriteLineAsync("apps "+hint);
                    previous=hint;
                }
                await Task.Delay(4000,token);
            }
        }catch(Exception ex) when(ex is OperationCanceledException or InvalidOperationException or IOException or System.Runtime.InteropServices.COMException){}
    }

    async void Observe(Target target){
        if(observing || Environment.TickCount64<nextRead)return;
        observing=true;
        int version=epoch;
        nextRead=Environment.TickCount64+450;
        bool Valid()=>version==epoch && Follow.IsOn && !muted && current==target && callWorker!=null;
        try{
            var frame=await new WindowDesktop(target).Capture(default);
            if(version!=epoch || !Follow.IsOn || muted || current!=target || callWorker==null)return;
            var bytes=Convert.FromBase64String(frame.Jpeg);
            var image=System.Security.Cryptography.SHA256.HashData(bytes);
            bool reuse=lastImage!=null && image.AsSpan().SequenceEqual(lastImage) && Environment.TickCount64-lastOcr<12000;
            if(!reuse){
                using var stream=new MemoryStream(bytes);
                var preview=new Microsoft.UI.Xaml.Media.Imaging.BitmapImage{DecodePixelWidth=252};
                await preview.SetSourceAsync(stream.AsRandomAccessStream());
                if(!Valid())return;
                LivePreview.Source=preview;LivePreview.Visibility=Visibility.Visible;
            }
            var text=reuse?visibleText:await ReadText(frame);
            if(version!=epoch || !Follow.IsOn || muted || current!=target || callWorker==null)return;
            observedAt=Environment.TickCount64;
            lastImage=image;
            if(!reuse)lastOcr=observedAt;
            visibleText=text;
            LocalState.Text="Ao vivo · "+(reuse?"Sem mudança · ":"")+(text.Length>0?$"OCR local · {text.Length} caracteres":"OCR local · sem texto legível")+
                $" · {DateTime.Now:HH:mm:ss}"+(installed.IsCompletedSuccessfully?$" · {installed.Result.Count} aplicativos":"");
            LocalState.Visibility=Visibility.Visible;
        }catch{
            if(version==epoch){
                ResetVision();
                nextRead=Environment.TickCount64+1500;
                LocalState.Text="Leitura local indisponível nesta janela";
                LocalState.Visibility=Visibility.Visible;
            }
        }finally{observing=false;}
    }

    async Task<string> LocalText(Target target,CancellationToken token){
        var version=epoch;
        string text=visibleText;
        if(text.Length==0 || Environment.TickCount64-observedAt>900)
            text=await ReadText(await new WindowDesktop(target).Capture(token));
        token.ThrowIfCancellationRequested();
        RefreshFocus();
        if(!Follow.IsOn || current!=target || version!=epoch)return "A janela mudou. Repita o pedido.";
        return text.Length==0?"Não encontrei texto legível.":text;
    }
}
