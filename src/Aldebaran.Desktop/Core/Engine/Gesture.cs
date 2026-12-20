namespace Aldebaran.Desktop.Core;

public static class Gesture
{
    public static (int X,int Y) Pixel(Frame frame,int x,int y)
    {
        if(frame.Width<=0 || frame.Height<=0 || x<0 || x>=frame.Width || y<0 || y>=frame.Height)
            throw new InvalidDataException("Ponto fora da imagem.");
        return (frame.Left+(int)((long)x*frame.OriginalWidth/frame.Width),
                frame.Top+(int)((long)y*frame.OriginalHeight/frame.Height));
    }

    // Never retain a pressed button after cancellation or a failed move.
    public static async Task Drag((int X,int Y) start,(int X,int Y) end,Action<int,int> move,
        Action<bool> press,Action guard,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        guard();
        move(start.X,start.Y);
        await Task.Delay(45,token);
        guard();
        try{
            press(true);
            for(int i=1;i<=20;i++){
                await Task.Delay(15,token);
                guard();
                move(start.X+(end.X-start.X)*i/20,start.Y+(end.Y-start.Y)*i/20);
            }
        }finally{press(false);}
    }
}
