using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Aldebaran.Desktop.Core;

// One click-through overlay. Coordinates are physical pixels like UI Automation bounds.
internal sealed class AgentPointer : IDisposable
{
    [DllImport("user32")] static extern int GetWindowLong(nint h,int index);
    [DllImport("user32")] static extern int SetWindowLong(nint h,int index,int value);
    [DllImport("user32")] static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    static AgentPointer? active;
    readonly TaskCompletionSource<Dispatcher> ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly CancellationTokenRegistration registration;
    Action<int,int,string>? move;
    Action? close;
    int disposed;

    AgentPointer(CancellationToken token)
    {
        registration=token.Register(Dispose);
        var thread=new Thread(Render){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public static AgentPointer Start(CancellationToken token)
    {
        active?.Dispose();
        return active=new AgentPointer(token);
    }

    void Render()
    {
        try{
            var panel=new StackPanel{Orientation=Orientation.Horizontal};
            var icon=new Grid{Width=50,Height=54};
            icon.Children.Add(new System.Windows.Shapes.Ellipse{Fill=new SolidColorBrush(Color.FromArgb(76,57,255,207)),Stroke=Brushes.Aquamarine,StrokeThickness=2,Height=48,Width=48});
            icon.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M12,9 L16,39 23,31 30,44 37,40 29,27 44,26 Z"),
                Fill=Brushes.Aquamarine,Stroke=Brushes.MidnightBlue,StrokeThickness=2.4});
            panel.Children.Add(icon);
            var title=new TextBlock{Text="Aldebaran",Foreground=Brushes.White,FontSize=14,FontWeight=FontWeights.SemiBold};
            panel.Children.Add(new Border{Background=new SolidColorBrush(Color.FromRgb(13,28,46)),CornerRadius=new CornerRadius(10),
                BorderThickness=new Thickness(1.5),BorderBrush=Brushes.Aquamarine,Padding=new Thickness(10,5,10,5),
                VerticalAlignment=VerticalAlignment.Center,Child=title});
            var win=new Window{Width=252,Height=56,ShowActivated=false,ShowInTaskbar=false,Topmost=true,
                AllowsTransparency=true,WindowStyle=WindowStyle.None,Background=Brushes.Transparent,Content=panel,
                Left=-10000,Top=-10000};
            var h=new WindowInteropHelper(win).EnsureHandle();
            SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000020);
            win.Show();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
            double duration=140, x=GetSystemMetrics(0)*.69,y=62,sx=x,sy=y,tx=x,ty=y;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            void Position(){
                var scale=VisualTreeHelper.GetDpi(win);
                SetWindowPos(h,-1,(int)(x-12*scale.DpiScaleX),(int)(y-9*scale.DpiScaleY),0,0,0x51);
            }
            Position();
            timer.Tick+=(_,_)=>{
                var t=1-Math.Pow(Math.Max(0,1-clock.ElapsedMilliseconds/duration),3);
                x=sx+(tx-sx)*t;y=sy+(ty-sy)*t;
                Position();
                if(t>=1)timer.Stop();
            };
            move=(a,b,label)=>{
                duration=label.Length==1?45:140;
                title.Text="Aldebaran · "+label;
                sx=x;sy=y;tx=a;ty=b;
                clock.Restart();timer.Start();
            };
            close=()=>{timer.Stop();win.Close();win.Dispatcher.InvokeShutdown();};
            ready.TrySetResult(win.Dispatcher);
            Dispatcher.Run();
        }catch(Exception e){ready.TrySetException(e);}
    }
    public async Task Idle(string state,CancellationToken token)
    {
        var d=await ready.Task.WaitAsync(token);
        await d.InvokeAsync(()=>move!((int)(GetSystemMetrics(0)*.69),62,state));
    }
    public static async Task Show(Rect rect,string label,CancellationToken token)
    {
        if(rect.IsEmpty || rect.Width<=0 || rect.Height<=0) throw new InvalidOperationException("Alvo invisível.");
        using var temporary=active==null?new AgentPointer(token):null;
        var pointer=temporary??active!;
        var d=await pointer.ready.Task.WaitAsync(token);
        await d.InvokeAsync(()=>pointer.move!((int)(rect.Left+rect.Width/2),(int)(rect.Top+rect.Height/2),label));
        await Task.Delay(label.Length==1?65:label=="Limpar"?185:310,token);
    }
    public static async Task Numbers(IReadOnlyList<Rect> boxes,CancellationToken token)
    {
        var pointer=active??throw new InvalidOperationException("Indicador indisponível.");
        var dispatcher=await pointer.ready.Task.WaitAsync(token);
        var badges=new List<Window>();
        try{
            await dispatcher.InvokeAsync(()=>{
                for(int i=0;i<boxes.Count;i++){
                    token.ThrowIfCancellationRequested();
                    var r=boxes[i];
                    var badge=new Window{Width=32,Height=22,ShowActivated=false,ShowInTaskbar=false,Topmost=true,
                        AllowsTransparency=true,WindowStyle=WindowStyle.None,Background=Brushes.Transparent,
                        Left=-10000,Top=-10000,Content=new Border{CornerRadius=new CornerRadius(5),
                            Background=Brushes.Aquamarine,BorderBrush=Brushes.MidnightBlue,BorderThickness=new Thickness(1),
                            Child=new TextBlock{Text=(i+1).ToString(),FontWeight=FontWeights.Bold,FontSize=14,
                                TextAlignment=TextAlignment.Center,Foreground=Brushes.MidnightBlue}}};
                    badges.Add(badge);
                    var h=new WindowInteropHelper(badge).EnsureHandle();
                    SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000020);
                    badge.Show();
                    SetWindowPos(h,-1,(int)r.Left,(int)r.Top,0,0,0x51);
                }
            });
            await Task.Delay(Timeout.Infinite,token);
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        finally{
            if(!dispatcher.HasShutdownStarted)await dispatcher.InvokeAsync(()=>{foreach(var badge in badges)badge.Close();});
        }
    }

    public static async Task Circle(int x,int y,Action guard,CancellationToken token)
    {
        var pointer=active??throw new InvalidOperationException("Indicador indisponível.");
        var dispatcher=await pointer.ready.Task.WaitAsync(token);
        Window? ring=null;
        try{
            await dispatcher.InvokeAsync(()=>{
                token.ThrowIfCancellationRequested();
                guard();
                ring=new Window{Width=100,Height=100,ShowActivated=false,ShowInTaskbar=false,Topmost=true,
                    AllowsTransparency=true,WindowStyle=WindowStyle.None,Background=Brushes.Transparent,
                    Left=-10000,Top=-10000,Content=new System.Windows.Shapes.Ellipse{
                        Stroke=Brushes.Aquamarine,StrokeThickness=5,Margin=new Thickness(6),
                        Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=6,ShadowDepth=0}}};
                var h=new WindowInteropHelper(ring).EnsureHandle();
                SetWindowLong(h,-20,GetWindowLong(h,-20)|0x08000020);
                ring.Show();
                SetWindowPos(h,-1,x-50,y-50,100,100,0x50);
                var scale=VisualTreeHelper.GetDpi(ring);
                int radius=(int)(50*scale.DpiScaleX);
                SetWindowPos(h,-1,x-radius,y-radius,2*radius,2*radius,0x50);
            });
            for(int i=0;i<30;i++){await Task.Delay(100,token);guard();}
        }finally{
            if(ring!=null && !dispatcher.HasShutdownStarted)await dispatcher.InvokeAsync(()=>ring.Close());
        }
    }

    public void Dispose()
    {
        if(Interlocked.Exchange(ref disposed,1)!=0)return;
        if(active==this)active=null;
        registration.Unregister();
        _=ready.Task.ContinueWith(t=>{if(t.IsCompletedSuccessfully)t.Result.BeginInvoke(close!);},TaskScheduler.Default);
    }
}
