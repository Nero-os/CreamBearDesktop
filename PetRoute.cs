namespace CreamBear;

internal record PetRoute(double From,int Direction,int Steps)
{
    public const double Stride=12, Seconds=0.36;
    public static PetRoute? Plan(double left,double min,double max,int preferred,int requested)
    {
        if (max<=min || left<min || left>max) return null;
        int direction=preferred<0?-1:1;
        if((direction<0?left-min:max-left)<Stride*requested)direction=-direction;
        var room=direction<0?left-min:max-left;
        var steps=Math.Min(requested,(int)(room/Stride));
        return steps<2 ? null : new(left,direction,steps);
    }
    public double Step(double seconds)
    {
        // Ramp into and out of the walk over half a step.
        var t=Math.Clamp(seconds/Seconds,0,Steps+.5);
        if(t<.5)return t*t;
        if(t>Steps)return Steps-Math.Pow(Steps+.5-t,2);
        return t-.25;
    }
    public double LeftAt(double step)=>From+Direction*Stride*step;
}
