using System.Windows.Automation;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
namespace Aldebaran.Desktop.Core;

public record Target(nint Handle,int Pid,string Title);
public class WindowDesktop(Target target) : IDesktop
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
        var k=Math.Min(1,1440d/Math.Max(bmp.Width,bmp.Height));
        using var small=new Bitmap(bmp,Math.Max(1,(int)(bmp.Width*k)),Math.Max(1,(int)(bmp.Height*k)));
        using var stream=new MemoryStream();
        small.Save(stream,ImageFormat.Jpeg);
        return new Frame(Convert.ToBase64String(stream.ToArray()),small.Width,small.Height,r.L,r.T,bmp.Width,bmp.Height);
    },token).WaitAsync(token);

    AutomationElement? field;
    public Task Execute(Step s,Frame f,CancellationToken token)=>Task.Run(async ()=>{
        void Guard(){
            token.ThrowIfCancellationRequested();
            var r=Bounds();
            if(r.L!=f.Left || r.T!=f.Top || r.R-r.L!=f.OriginalWidth || r.B-r.T!=f.OriginalHeight)
                throw new InvalidOperationException("A janela mudou de posição ou tamanho.");
        }
        Guard();
        var root=AutomationElement.FromHandle(target.Handle);
        var elements=root.FindAll(TreeScope.Descendants,Condition.TrueCondition).Cast<AutomationElement>()
            .Where(a=>a.Current.IsEnabled && !a.Current.IsOffscreen).ToList();
        const string unsupported="O controle não permite esta ação por acessibilidade. Seu mouse permanece livre.";
        if(s.action=="click"){
            double x=f.Left+s.x!.Value*(double)f.OriginalWidth/f.Width;
            double y=f.Top+s.y!.Value*(double)f.OriginalHeight/f.Height;
            field=null;
            foreach(var a in elements.Where(a=>a.Current.BoundingRectangle.Contains(x,y))
                .OrderBy(a=>a.Current.BoundingRectangle.Width*a.Current.BoundingRectangle.Height)){
                bool edit=a.Current.ControlType==ControlType.Edit && !a.Current.IsPassword;
                object? pattern=null;
                if(!edit && !a.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)) continue;
                var bounds=a.Current.BoundingRectangle;
                await AgentPointer.Show(bounds,edit?"Selecionar campo":"Clicar",token);
                Guard();
                if(a.Current.BoundingRectangle!=bounds) throw new InvalidOperationException("O controle mudou.");
                if(edit) field=a;
                else ((InvokePattern)pattern!).Invoke();
                return;
            }
        }
        if(s.action=="type" && field!=null && elements.Any(a=>Automation.Compare(a,field)) &&
           !field.Current.IsPassword && field.TryGetCurrentPattern(ValuePattern.Pattern,out var value)){
            var v=(ValuePattern)value;
            if(!v.Current.IsReadOnly && v.Current.Value.Length==0){
                await AgentPointer.Show(field.Current.BoundingRectangle,"Preencher",token);
                Guard();
                if(v.Current.Value.Length!=0) throw new InvalidOperationException("O campo já tem conteúdo.");
                v.SetValue(s.text!);
                field=null;
                return;
            }
        }
        throw new InvalidOperationException(unsupported);
    },token);
}
