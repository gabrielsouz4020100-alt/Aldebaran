using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using System.Windows.Automation;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    List<ControlMap.Hint> numbers=new();
    CancellationTokenSource? badges;
    Target? numberedTarget;

    void HideNumbers()
    {
        badges?.Cancel();badges?.Dispose();badges=null;
        numberedTarget=null;numbers.Clear();
    }

    async Task<string> ShowNumbers(CancellationToken token)
    {
        HideNumbers();
        RefreshFocus();
        if(!Follow.IsOn || current is not Target target || !Navigation.Browser(target))
            return "Ative a visão e escolha o navegador.";
        if(Navigation.Foreground==WinRT.Interop.WindowNative.GetWindowHandle(this))
            await Task.Run(()=>Navigation.Focus(target,token),token);
        List<ControlMap.Hint> hints=new();
        for(int i=0;i<5 && hints.Count==0;i++){
            if(i>0)await Task.Delay(300,token);
            if(Navigation.Foreground!=target.Handle || current!=target || !Follow.IsOn || muted)
                return "Pausada · a janela mudou.";
            var frame=await new WindowDesktop(target).Capture(token);
            hints=await Task.Run(()=>ControlMap.Read(target,frame,token).VisibleHints(token),token);
        }
        if(Navigation.Foreground!=target.Handle || current!=target || !Follow.IsOn || muted)
            return "Pausada · a janela mudou.";
        if(hints.Count==0)return "Não encontrei controles visíveis na página.";
        numbers=hints;numberedTarget=target;
        badges=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        _=AgentPointer.Numbers(hints.Select(h=>h.Bounds).ToArray(),badges.Token);
        return $"{numbers.Count} alvo(s) · diga “clique no número um” em até 25 segundos.";
    }

    async Task<string?> ButtonRequest(string label,bool click,CancellationToken token,string? text=null,string? alternate=null,bool chat=false,ControlMap.Hint? hint=null)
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
            if(chat && (!Navigation.Browser(target) || !await Task.Run(()=>surface.WhatsAppWeb(ct),ct)))
                return "Não encontrei o WhatsApp Web em foco.";
            // Re-observe dynamic pages only before input. Never repeat a click to infer success.
            Frame frame;
            ControlMap map;
            ControlMap.Item? item;
            for(int attempt=0;;attempt++){
                frame=await surface.Capture(ct);
                map=surface.Map=await Task.Run(()=>ControlMap.Read(target,frame,ct),ct).WaitAsync(TimeSpan.FromSeconds(3),ct);
                item=hint!=null?map.Reacquire(hint):chat?map.Chat(label):map.Match(label);
                if(attempt==2 || hint!=null || !click || text!=null)break;
                if(item!=null){
                    await Task.Delay(65,ct);
                    try{if(item.Node.Current.BoundingRectangle==item.Bounds && item.Node.Current.Name==item.Name)break;}
                    catch(ElementNotAvailableException){}
                }
                if(Navigation.Foreground!=target.Handle)return "Pausada · a janela mudou.";
                await Task.Delay(170,ct);
            }
            if(hint!=null && item==null)return "Pausada · o alvo mudou. Diga “mostrar números” novamente.";
            if(chat && hint!=null && item!=null && map.Chat(label)?.Bounds!=item.Bounds)
                return "Pausada · o número não corresponde ao título de uma conversa.";
            if(chat && item==null)return "Não encontrei uma conversa visível com esse nome. Diga o nome completo como aparece na lista.";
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
            if(chat)await surface.PrepareTextClick(step,frame,ct);
            else if(visual==null)await surface.Prepare(step,frame,ct);
            else{
                Via.Text="Texto na tela · OCR local";
                await surface.PrepareTextClick(step,frame,ct);
            }
            bool direct=visual==null && item!=null && Navigation.Browser(target) &&
                await Task.Run(()=>surface.DirectNavigation(label),ct);
            if(!surface.FocusOnly && !direct && !chat){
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
            if(chat && !await Task.Run(()=>surface.WhatsAppWeb(ct),ct))return "Pausada · a página mudou.";
            await surface.Execute(step,frame,ct);
            if(chat){
                for(int i=0;i<7;i++){
                    await Task.Delay(225,ct);
                    if(Navigation.Foreground!=target.Handle)break;
                    var selected=await Task.Run(()=>{
                        if(!surface.WhatsAppWeb(ct))return false;
                        for(var a=item!.Node;a!=null && a.Current.ControlType!=ControlType.DataGrid;a=TreeWalker.RawViewWalker.GetParent(a))
                            if(a.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var p) && ((SelectionItemPattern)p).Current.IsSelected)
                                return LocalButton.ChatTitle(item.Name)==LocalButton.ChatTitle(item.Node.Current.Name);
                        return false;
                    },ct);
                    if(selected){ProgressJob("Verificado · conversa selecionada");return "Conversa selecionada · "+label;}
                }
                return "Pausada · clique enviado, sem confirmação da seleção. Não repeti.";
            }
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
