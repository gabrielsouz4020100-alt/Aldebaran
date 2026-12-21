using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Windows.Automation;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    async Task<string?> ButtonRequest(string label,bool click,CancellationToken token,string? text=null,string? alternate=null)
    {
        RefreshFocus();
        if(!Follow.IsOn || current is not Target target)return "Ative a visão e escolha a janela.";
        using var scope=CancellationTokenSource.CreateLinkedTokenSource(token);
        visionRequest=scope;
        var ct=scope.Token;
        try{
            Via.Text="Controles locais · Windows";Via.Visibility=Visibility.Visible;
            var own=WinRT.Interop.WindowNative.GetWindowHandle(this);
            if(Navigation.Foreground==own && click)await Task.Run(()=>Navigation.Focus(target,ct),ct);
            var surface=new WindowDesktop(target);
            var frame=await surface.Capture(ct);
            var map=surface.Map=await Task.Run(()=>ControlMap.Read(target,frame,ct),ct).WaitAsync(TimeSpan.FromSeconds(3),ct);
            var item=map.Match(label);
            if(item==null && click && text==null && alternate!=null && map.UniqueLink(alternate) is {} candidate){
                item=candidate;
                label=candidate.Name;
            }
            var visual=item==null && click && text==null?await TextClick(frame,label):null;
            if(item==null && visual==null)return null;
            if(!click && item!=null){
                await AgentPointer.Show(item.Bounds,label,ct);
                return "Apontei para "+label+".";
            }
            bool Current()=>Navigation.Foreground==target.Handle && VisualConnector.Title(target.Handle)==target.Title;
            if(!Current())return "Pausada · a janela mudou.";
            if(text!=null && item!=null){
                var result=await surface.FillNamed(item,frame,text,async proposal=>{
                    if(!Current() || !await Confirm(proposal,frame,target,ct))return false;
                    if(Navigation.Foreground!=target.Handle && Navigation.Foreground!=own)return false;
                    await Task.Run(()=>Navigation.Focus(target,ct),ct);
                    return Current();
                },ct);
                if(result.StartsWith("Campo preenchido"))ProgressJob("Verificado · valor do campo conferido");
                return result;
            }
            var step=visual??map.Named(item!,"click");
            if(visual==null)await surface.Prepare(step,frame,ct);
            else{
                Via.Text="Texto na tela · OCR local";
                await surface.PrepareTextClick(step,frame,ct);
            }
            bool direct=visual==null && item!=null && Navigation.Browser(target) &&
                await Task.Run(()=>surface.DirectNavigation(label),ct);
            if(!surface.FocusOnly && !direct){
                if(surface.PixelClick)step=step with{message="Clique físico por imagem. "+step.message};
                if(!await Confirm(step,frame,target,ct))return "Clique cancelado.";
                var h=Navigation.Foreground;
                if(h!=target.Handle && h!=own)return "Pausada · outra janela assumiu o foco.";
                await Task.Run(()=>Navigation.Focus(target,ct),ct);
            }
            if(!Current())return "Pausada · o destino mudou.";
            if(visual!=null){
                var fresh=await surface.Capture(ct);
                if(await TextClick(fresh,label)!=step || !Current())
                    return "Pausada · o texto mudou de posição.";
            }
            if(direct && surface.Destination!=null && await Task.Run(()=>surface.AtDestination(ct),ct))
                return "Já está aberta a página de "+item!.Name+".";
            await surface.Execute(step,frame,ct);
            if(direct && surface.Destination!=null){
                Status.Text="Conferindo o destino no navegador…";
                for(int i=0;i<24;i++){
                    await Task.Delay(220,ct);
                    if(Navigation.Foreground!=target.Handle)break;
                    try{
                        if(!await Task.Run(()=>surface.AtDestination(ct),ct))continue;
                        await Task.Delay(250,ct);
                        if(!await Task.Run(()=>surface.AtDestination(ct),ct))continue;
                        RefreshFocus();
                        ProgressJob("Verificado · endereço de destino conferido");
                        return "Abri "+item!.Name+" · endereço conferido.";
                    }catch(ElementNotAvailableException){}
                }
                return "Pausada · clique enviado, mas o destino não foi confirmado. Não repeti.";
            }
            foreach(int delay in new[]{100,230,450,750}){
                await Task.Delay(delay,ct);
                if(Navigation.Foreground!=target.Handle)break;
                var after=await surface.Capture(ct);
                var evidence=await surface.Verify(step,frame,after,ct);
                if(evidence!=null){
                    if(evidence.StartsWith("Imagem"))return "Pausada · a imagem mudou, mas não confirmei o resultado. Não repeti.";
                    ProgressJob("Verificado · "+evidence);
                    return surface.FocusOnly?"Campo em foco · "+label:"Acionei "+label+". "+evidence;
                }
            }
            return "Pausada · clique enviado, mas não confirmei o efeito. Não repeti.";
        }catch(TimeoutException){return "Pausada · janela sem resposta. Confira o último passo.";}
        finally{visionRequest=null;}
    }
}
