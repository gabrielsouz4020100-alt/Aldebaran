using System.Windows.Automation;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
namespace Aldebaran.Desktop.Core;

public record Target(nint Handle,int Pid,string Title);
public partial class WindowDesktop(Target target) : IDesktop, ICheckedDesktop
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L,T,R,B; }
    [DllImport("user32")] static extern bool GetWindowRect(nint h,out Rect r);
    [DllImport("user32")] static extern bool PrintWindow(nint h,nint dc,uint flags);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    delegate bool Visitor(nint handle,nint state);
    [DllImport("user32")] static extern bool EnumWindows(Visitor visitor,nint state);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint h,System.Text.StringBuilder text,int length);
    [DllImport("user32")] static extern nint GetWindow(nint h,uint cmd);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h,int attr,out int value,int size);
    public static List<Target> List()
    {
        var result=new List<Target>();
        var title=new System.Text.StringBuilder(512);
        EnumWindows((h,state)=>{
            if(!IsWindowVisible(h) || GetWindow(h,4)!=0 || GetWindowText(h,title,title.Capacity)==0)return true;
            GetWindowThreadProcessId(h,out int pid);
            if(pid==Environment.ProcessId || pid==0 || title.ToString()=="Program Manager")return true;
            if(DwmGetWindowAttribute(h,14,out int cloak,4)==0 && cloak!=0)return true;
            result.Add(new(h,pid,title.ToString()));
            return true;
        },0);
        return result;
    }
    void Check()
    {
        var h=target.Handle;
        GetWindowThreadProcessId(h,out var pid);
        if(pid!=target.Pid || IsIconic(h) || !IsWindowVisible(h))
            throw new InvalidOperationException("Janela indisponível ou sem foco.");
    }
    Rect Bounds()
    {
        Check();
        if(!GetWindowRect(target.Handle,out var r) || r.R<=r.L || r.B<=r.T || (long)(r.R-r.L)*(r.B-r.T)>35000000)
            throw new InvalidOperationException("Tamanho de janela inválido.");
        return r;
    }
    bool detailed;
    public void Detail()=>detailed=true;
    public Task<Frame> Capture(CancellationToken token)=>Task.Run(()=>{
        var r=Bounds();
        using var bmp=new Bitmap(r.R-r.L,r.B-r.T,PixelFormat.Format24bppRgb);
        using(var g=Graphics.FromImage(bmp)){
            var dc=g.GetHdc();
            try {
                if(!PrintWindow(target.Handle,dc,2)) throw new InvalidOperationException("O aplicativo recusou a captura.");
            } finally {g.ReleaseHdc(dc);}
        }
        Check();
        var k=Math.Min(1,(detailed?2880d:1440d)/Math.Max(bmp.Width,bmp.Height));
        using var small=new Bitmap(bmp,Math.Max(1,(int)(bmp.Width*k)),Math.Max(1,(int)(bmp.Height*k)));
        using var stream=new MemoryStream();
        small.Save(stream,ImageFormat.Jpeg);
        return new Frame(Convert.ToBase64String(stream.ToArray()),small.Width,small.Height,r.L,r.T,bmp.Width,bmp.Height);
    },token).WaitAsync(token);

    [DllImport("user32")] static extern nint GetForegroundWindow();
    AutomationElement? field,planned;
    System.Windows.Rect bounds;
    string? controlName;
    double scrollStart;
    bool marked;
    bool plannedEdit;

    void Guard(Frame f,bool requireFocus=true){
        var r=Bounds();
        if((requireFocus && GetForegroundWindow()!=target.Handle) || r.L!=f.Left || r.T!=f.Top ||
            r.R-r.L!=f.OriginalWidth || r.B-r.T!=f.OriginalHeight)
            throw new InvalidOperationException("A janela ou o foco mudou. Ação interrompida.");
    }
    static (double X,double Y) Point(Step s,Frame f)=>
        (f.Left+s.x!.Value*(double)f.OriginalWidth/f.Width,f.Top+s.y!.Value*(double)f.OriginalHeight/f.Height);

    static IEnumerable<AutomationElement> Controls(nint handle)=>
        AutomationElement.FromHandle(handle).FindAll(TreeScope.Descendants,Condition.TrueCondition)
        .Cast<AutomationElement>().Where(a=>a.Current.IsEnabled && !a.Current.IsOffscreen && !a.Current.IsPassword &&
            !a.Current.BoundingRectangle.IsEmpty);

    static bool Clickable(AutomationElement a)=>a.Current.ControlType==ControlType.Edit ||
        a.TryGetCurrentPattern(InvokePattern.Pattern,out _) || a.TryGetCurrentPattern(SelectionItemPattern.Pattern,out _) ||
        a.TryGetCurrentPattern(TogglePattern.Pattern,out _) || a.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out _);

    AutomationElement Resolve(Step s,Frame f){
        if(s.action=="click" && s.control!=null)
            return (Map??throw new InvalidOperationException("Mapa de controles indisponível.")).Resolve(s,f);
        var nodes=Controls(target.Handle);
        if(s.action=="key")return nodes.FirstOrDefault(a=>a.Current.HasKeyboardFocus&&a.Current.ControlType!=ControlType.MenuBar&&a.Current.ControlType!=ControlType.TitleBar)??throw new InvalidOperationException("Sem controle em foco.");
        if(s.action=="type" && field!=null && nodes.Any(a=>Automation.Compare(a,field)))return field;
        if(s.action=="scroll"){
            var panel=nodes.Where(a=>a.TryGetCurrentPattern(ScrollPattern.Pattern,out var p) &&
                ((ScrollPattern)p).Current.VerticallyScrollable)
                .OrderByDescending(a=>a.Current.BoundingRectangle.Width*a.Current.BoundingRectangle.Height).FirstOrDefault();
            if(panel!=null)return panel;
        }
        if(s.action=="click"){
            var (x,y)=Point(s,f);
            var control=nodes.Where(a=>a.Current.BoundingRectangle.Contains(x,y) &&
                Clickable(a))
                .OrderBy(a=>a.Current.BoundingRectangle.Width*a.Current.BoundingRectangle.Height).FirstOrDefault();
            if(control!=null)return control;
            throw new NoAccessibleControl();
        }
        throw new InvalidOperationException("Controle ausente ou incompatível com a ação.");
    }

    sealed class NoAccessibleControl:Exception{}
    public Task Prepare(Step s,Frame f,CancellationToken token)=>Task.Run(()=>{
        token.ThrowIfCancellationRequested();
        Guard(f);
        Destination=null;
        marked=false;
        plannedEdit=false;
        PixelClick=false;
        if(s.action is "mark" or "drag")return;
        try{planned=Resolve(s,f);}
        catch(NoAccessibleControl) when(s.action=="click" && s.control==null){
            planned=null;
            PixelClick=true;
            CheckClickPoint(s,f);
            return;
        }
        if(s.action=="click" && !Clickable(planned)){
            PixelClick=true;
            CheckClickPoint(s,f);
        }
        bounds=planned.Current.BoundingRectangle;
        controlName=planned.Current.Name;
        if(s.action=="click")plannedEdit=planned.Current.ControlType==ControlType.Edit;
        if(s.action=="type" && (!planned.Current.HasKeyboardFocus || planned.Current.IsPassword))
            throw new InvalidOperationException("O campo selecionado perdeu o foco.");
    },token).WaitAsync(TimeSpan.FromSeconds(4),token);

    static bool SameRegion(Frame before,Frame now,int x,int y){
        if(before.Jpeg==now.Jpeg)return true;
        using var a=new MemoryStream(Convert.FromBase64String(before.Jpeg));
        using var b=new MemoryStream(Convert.FromBase64String(now.Jpeg));
        using var oldImage=new Bitmap(a);
        using var newImage=new Bitmap(b);
        int changed=0,count=0;
        for(int j=Math.Max(0,y-22);j<Math.Min(before.Height,y+22);j+=2)
        for(int i=Math.Max(0,x-34);i<Math.Min(before.Width,x+34);i+=2){
            var left=oldImage.GetPixel(i,j);var right=newImage.GetPixel(i,j);
            if(Math.Abs(left.R-right.R)+Math.Abs(left.G-right.G)+Math.Abs(left.B-right.B)>75)changed++;
            count++;
        }
        return count>0 && changed*12<count;
    }

    public Task Execute(Step s,Frame f,CancellationToken token)=>Task.Run(async ()=>{
        token.ThrowIfCancellationRequested();
        Guard(f);
        if(s.action is "mark" or "click" && Destination==null){
            var fresh=await Capture(token);
            Guard(f);
            if(!SameRegion(f,fresh,s.x!.Value,s.y!.Value))
                throw new InvalidOperationException("A área do alvo mudou. Reavalie a tela.");
        }
        if(s.action=="mark"){
            var (x,y)=Point(s,f);
            await AgentPointer.Circle((int)x,(int)y,()=>Guard(f),token);
            marked=true;
            return;
        }
        if(s.action=="drag"){
            if((await Capture(token)).Jpeg!=f.Jpeg)throw new InvalidOperationException("Imagem alterada. Reavalie o arrasto.");
            await Drag(s,f,token);
            return;
        }
        if(s.action=="click" && PixelClick){
            if(s.control!=null)Resolve(s,f);
            await ClickPoint(s,f,token);
            return;
        }
        var node=Resolve(s,f);
        void Recheck(){
            token.ThrowIfCancellationRequested();
            Guard(f);
            if(planned==null || !Automation.Compare(planned,node) || node.Current.IsPassword ||
                !node.Current.IsEnabled || node.Current.IsOffscreen || node.Current.BoundingRectangle!=bounds ||
                node.Current.Name!=controlName || (Destination!=null && LinkValue(node)!=Destination.OriginalString))
                throw new InvalidOperationException("O controle mudou depois da proposta.");
        }
        Recheck();
        if(s.action=="key"){Key(s,f,token);return;}
        await AgentPointer.Show(bounds,s.action=="type"?"Preencher":s.action=="scroll"?"Rolar":plannedEdit?"Selecionar":"Clicar",token);
        Recheck();
        if(s.action=="scroll"){
            var scroll=(ScrollPattern)node.GetCurrentPattern(ScrollPattern.Pattern);
            scrollStart=scroll.Current.VerticalScrollPercent;
            Recheck();
            scroll.Scroll(ScrollAmount.NoAmount,s.text=="down"?ScrollAmount.LargeIncrement:ScrollAmount.LargeDecrement);
            return;
        }
        if(s.action=="click"){
            field=null;
            if(plannedEdit){
                node.SetFocus();
                field=node;
            }else if(node.TryGetCurrentPattern(InvokePattern.Pattern,out var invoke))((InvokePattern)invoke).Invoke();
            else if(node.TryGetCurrentPattern(SelectionItemPattern.Pattern,out var select))((SelectionItemPattern)select).Select();
            else if(node.TryGetCurrentPattern(TogglePattern.Pattern,out var toggle))((TogglePattern)toggle).Toggle();
            else if(node.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var expand)){
                var menu=(ExpandCollapsePattern)expand;
                if(menu.Current.ExpandCollapseState==ExpandCollapseState.Collapsed)menu.Expand();
                else throw new InvalidOperationException("Menu já aberto. Confira as opções.");
            }else throw new InvalidOperationException("O controle não aceita o clique.");
            return;
        }
        if(s.action=="type" && field!=null && Automation.Compare(node,field) && node.Current.HasKeyboardFocus &&
            node.TryGetCurrentPattern(ValuePattern.Pattern,out var value)){
            var v=(ValuePattern)value;
            Recheck();
            if(!v.Current.IsReadOnly && node.Current.HasKeyboardFocus && v.Current.Value.Length==0){
                v.SetValue(s.text!);
                field=null;
                return;
            }
        }
        throw new InvalidOperationException("O campo perdeu o foco ou já tem conteúdo.");
    },token);

    public Task<string?> Verify(Step s,Frame before,Frame after,CancellationToken token)=>Task.Run<string?>(()=>{
        token.ThrowIfCancellationRequested();
        Guard(after);
        if(s.action=="mark")return marked?"Destaque temporário exibido":null;
        if(s.action=="drag")return before.Jpeg!=after.Jpeg?"Imagem alterada após arrasto. Confira o destino.":null;
        if(s.action=="click" && PixelClick)return before.Jpeg!=after.Jpeg?"Imagem mudou após clique visual. Verifique o efeito.":null;
        if(planned==null)return null;
        if(s.action=="key" && s.text=="tab")return !planned.Current.HasKeyboardFocus &&
            Controls(target.Handle).Any(a=>a.Current.HasKeyboardFocus)?"Foco transferido":null;
        if(plannedEdit)return planned.Current.HasKeyboardFocus?"Campo em foco":null;
        if(s.action=="type"){
            if(!planned.Current.HasKeyboardFocus || planned.Current.IsPassword)return null;
            var value=(ValuePattern)planned.GetCurrentPattern(ValuePattern.Pattern);
            return value.Current.Value==s.text?"Valor do campo conferido":null;
        }
        if(s.action=="scroll"){
            var now=((ScrollPattern)planned.GetCurrentPattern(ScrollPattern.Pattern)).Current.VerticalScrollPercent;
            return now>=0 && scrollStart>=0 && (s.text=="down"?now>scrollStart:now<scrollStart)?"Rolagem na direção solicitada":null;
        }
        return before.Jpeg!=after.Jpeg?(s.action=="key"?"Imagem mudou após a tecla":"Imagem mudou após o clique. Confira o efeito na nova imagem."):null;
    },token);
}
