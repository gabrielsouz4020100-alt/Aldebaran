using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Windows.Automation;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    static AutomationElement? FindButton(Target target,string label,CancellationToken token)
    {
        var root=AutomationElement.FromHandle(target.Handle);
        if(root.Current.ProcessId!=target.Pid)throw new InvalidOperationException("A janela mudou.");
        var elements=root.FindAll(TreeScope.Descendants,new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
            new PropertyCondition(AutomationElement.IsOffscreenProperty,false),
            new PropertyCondition(AutomationElement.IsEnabledProperty,true)));
        AutomationElement? found=null;
        foreach(AutomationElement button in elements){
            token.ThrowIfCancellationRequested();
            if(button.Current.IsPassword || VoicePlanner.Clean(button.Current.Name)!=label)continue;
            if(found!=null)throw new InvalidOperationException("Há mais de um botão com esse nome. Não cliquei.");
            found=button;
        }
        return found;
    }
    async Task<string> ButtonRequest(string label,bool click,CancellationToken token)
    {
        RefreshFocus();
        if(!Follow.IsOn || current is not Target target)return "Ative a visão e escolha a janela.";
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(token);
        visionRequest=scope;
        var ct=scope.Token;
        try{
            Via.Text="Botão local · Windows";Via.Visibility=Visibility.Visible;
            var button=await Task.Run(()=>FindButton(target,label,ct),ct).WaitAsync(TimeSpan.FromSeconds(3),ct);
            if(button==null)return "Não encontrei um botão visível com esse nome.";
            var rect=button.Current.BoundingRectangle;
            if(rect.IsEmpty || rect.Width<1 || rect.Height<1)return "Não consigo localizar o botão.";
            if(!click){
                await AgentPointer.Show(rect,label,ct);
                await Task.Delay(850,ct);
                return "Apontei para "+label+".";
            }
            var surface=new WindowDesktop(target);
            var frame=await surface.Capture(ct);
            int x=(int)((rect.Left+rect.Width/2-frame.Left)*frame.Width/frame.OriginalWidth);
            int y=(int)((rect.Top+rect.Height/2-frame.Top)*frame.Height/frame.OriginalHeight);
            if(x<0 || y<0 || x>=frame.Width || y>=frame.Height)return "Não consigo confirmar a posição do botão.";
            var step=new Step("click","Windows · botão "+label,x,y);
            if(!await Confirm(step,frame,target,ct))return "Clique cancelado.";
            var h=Navigation.Foreground;
            if(h!=target.Handle && h!=WinRT.Interop.WindowNative.GetWindowHandle(this))return "Não cliquei. Outra janela assumiu o foco.";
            await Task.Run(async ()=>{
                await Navigation.Focus(target,ct);
                await AgentPointer.Show(rect,label,ct);
                var fresh=FindButton(target,label,ct);
                if(Navigation.Foreground!=target.Handle || fresh==null || !Automation.Compare(button,fresh) || fresh.Current.BoundingRectangle!=rect ||
                    !fresh.TryGetCurrentPattern(InvokePattern.Pattern,out var invoke))
                    throw new InvalidOperationException("Não consegui confirmar o mesmo botão. Não cliquei.");
                ct.ThrowIfCancellationRequested();
                ((InvokePattern)invoke).Invoke();
            },ct);
            foreach(int delay in new[]{120,260,550}){
                await Task.Delay(delay,ct);
                if(Navigation.Foreground!=target.Handle)break;
                var after=await surface.Capture(ct);
                if(after.Left==frame.Left && after.Top==frame.Top && after.OriginalWidth==frame.OriginalWidth &&
                   after.OriginalHeight==frame.OriginalHeight && after.Jpeg!=frame.Jpeg){
                    ProgressJob("Verificado · Imagem alterada após o clique");
                    return "Acionei "+label+". A janela mudou. Confira o resultado.";
                }
            }
            return "Pausada · clique enviado, mas não confirmei o efeito. Não repeti.";
        }catch(TimeoutException){return "A janela demorou a responder. Não cliquei.";}
        finally{visionRequest=null;}
    }
}
