namespace Aura;

internal sealed class ContinuousBudget
{
    private readonly PriorityQueue<int,long> living = new();
    private long window;
    private int spent, alive;

    internal static int Lod(double squared,int start)
    {
        double d=squared/(start*start);
        return d<1 ? 1 : d<4 ? 2 : d<9 ? 4 : d<16 ? 8 : 0;
    }

    internal int Available(long now,int limit)
    {
        if (now-window>=1000) { window=now; spent=0; }
        while (living.TryPeek(out _,out var end) && end<=now) alive-=living.Dequeue();
        return Math.Max(0,Math.Min(limit-spent,2*limit-alive));
    }

    internal void Charge(long now,int count,float maxLife)
    {
        if (count<=0) return;
        spent+=count;
        alive+=count;
        living.Enqueue(count,now+(long)Math.Ceiling(maxLife*1000));
    }
}
