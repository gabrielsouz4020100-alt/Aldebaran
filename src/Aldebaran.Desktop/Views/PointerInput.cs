using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Aldebaran.Desktop.Core;

public partial class WindowDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    struct Position { public int X,Y; }
    [DllImport("user32")] static extern nint WindowFromPoint(Position p);
    [DllImport("user32")] static extern nint GetAncestor(nint h,uint flags);
    [DllImport("user32")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32")] static extern bool GetCursorPos(out Position p);
    [DllImport("user32")] static extern bool ClientToScreen(nint h,ref Position p);
    [DllImport("user32")] static extern bool GetClientRect(nint h,out Rect rect);
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input64 {
        [FieldOffset(0)] public uint kind;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint keyFlags;
        [FieldOffset(20)] public uint mouseFlags;
    }
    [DllImport("user32")] static extern uint SendInput(uint count,Input64[] events,int size);
    static void Send(params Input64[] events){
        if(IntPtr.Size!=8 || SendInput((uint)events.Length,events,40)!=events.Length)
            throw new InvalidOperationException("O Windows não confirmou a entrada.");
    }
    static void NoModifiers(){
        foreach(int code in new[]{16,17,18,91,92,27})
            if(GetAsyncKeyState(code)<0)throw new InvalidOperationException("Tecla pressionada. Ação interrompida.");
    }
    void Key(Step step,Frame f,CancellationToken token){
        ushort code=step.text switch{"tab"=>9,"left"=>37,"up"=>38,"right"=>39,"down"=>40,_=>throw new InvalidDataException()};
        NoModifiers();
        token.ThrowIfCancellationRequested();
        Guard(f);
        if(planned==null || !planned.Current.HasKeyboardFocus || planned.Current.IsPassword || GetAsyncKeyState(code)<0)
            throw new InvalidOperationException("Foco ou teclado indisponível.");
        var release=new Input64{kind=1,key=code,keyFlags=2};
        try{Send(new Input64{kind=1,key=code},release);}
        catch{Send(release);throw;}
    }

    Position CheckClickPoint(Step step,Frame frame)
    {
        Guard(frame);
        var (x,y)=Gesture.Pixel(frame,step.x!.Value,step.y!.Value);
        var pos=new Position{X=x,Y=y};
        var origin=new Position();
        if(!ClientToScreen(target.Handle,ref origin) || !GetClientRect(target.Handle,out var area) ||
            x<origin.X || y<origin.Y || x>=origin.X+area.R || y>=origin.Y+area.B ||
            GetAncestor(WindowFromPoint(pos),2)!=target.Handle || GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0)
            throw new InvalidOperationException("O ponto está encoberto ou fora da janela.");
        var element=AutomationElement.FromPoint(new System.Windows.Point(x,y));
        if(element==null || element.Current.IsPassword || !element.Current.IsEnabled)
            throw new InvalidOperationException("Ponto protegido ou indisponível.");
        NoModifiers();
        return pos;
    }

    internal Task PrepareTextClick(Step step,Frame frame,CancellationToken token)=>Task.Run(()=>{
        token.ThrowIfCancellationRequested();
        if(step.action!="click" || step.control!=null)throw new InvalidDataException();
        CheckClickPoint(step,frame);
        planned=null;
        plannedEdit=false;
        PixelClick=true;
    },token);

    async Task ClickPoint(Step step,Frame frame,CancellationToken token)
    {
        var point=CheckClickPoint(step,frame);
        token.ThrowIfCancellationRequested();
        if(!SetCursorPos(point.X,point.Y))throw new InvalidOperationException("O Windows recusou o ponteiro.");
        await Task.Delay(90,token);
        var fresh=await Capture(token);
        if(!SameRegion(frame,fresh,step.x!.Value,step.y!.Value))
            throw new InvalidOperationException("O alvo mudou ao mover o ponteiro.");
        CheckClickPoint(step,frame);
        if(!GetCursorPos(out var now) || now.X!=point.X || now.Y!=point.Y)
            throw new InvalidOperationException("O mouse foi movido. Não cliquei.");
        token.ThrowIfCancellationRequested();
        Guard(frame);
        try{Send(new Input64{mouseFlags=2},new Input64{mouseFlags=4});}
        catch{Send(new Input64{mouseFlags=4});throw;}
    }

    async Task Drag(Step step,Frame f,CancellationToken token){
        var start=Gesture.Pixel(f,step.x!.Value,step.y!.Value);
        var end=Gesture.Pixel(f,step.x2!.Value,step.y2!.Value);
        if(GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0)throw new InvalidOperationException("Mouse em uso.");
        Position? prior=null;
        void CheckPoint(int x,int y){
            var origin=new Position();
            if(!ClientToScreen(target.Handle,ref origin) || !GetClientRect(target.Handle,out var area) ||
                x<origin.X || y<origin.Y || x>=origin.X+area.R || y>=origin.Y+area.B ||
                GetAncestor(WindowFromPoint(new Position{X=x,Y=y}),2)!=target.Handle)
                throw new InvalidOperationException("Arrasto fora da área visível da janela.");
        }
        void CheckDrag(){
            token.ThrowIfCancellationRequested();
            Guard(f);
            NoModifiers();
            if(prior is Position p){
                if(!GetCursorPos(out var now) || Math.Abs(now.X-p.X)>2 || Math.Abs(now.Y-p.Y)>2)
                    throw new InvalidOperationException("O mouse foi movido. Arrasto interrompido.");
                CheckPoint(p.X,p.Y);
            }
        }
        CheckPoint(start.X,start.Y);CheckPoint(end.X,end.Y);
        await Gesture.Drag(start,end,(x,y)=>{
            CheckPoint(x,y);
            if(!SetCursorPos(x,y))throw new InvalidOperationException("O Windows recusou a posição.");
            prior=new Position{X=x,Y=y};
        },pressed=>Send(new Input64{mouseFlags=pressed?2u:4u}),CheckDrag,token);
    }
}
