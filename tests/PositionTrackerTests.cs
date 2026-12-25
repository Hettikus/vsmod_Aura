using Aura;
using Vintagestory.API.Common;

internal static class PositionTrackerTests
{
    internal static void Run(Action<bool,string> check)
    {
        var schedule = new Schedule();
        var tracker = new PositionTracker(schedule);
        var player = new EntityPlayer();
        var pos = player.Pos;
        pos.X = -0.75;
        pos.Y = 10;
        int visits = 0, heights = 0;
        var last = PositionChange.None;
        var slow = tracker.Subscribe(player, 0, 2000, PositionChange.Vertical | PositionChange.Dimension,
            (_, _, _) => heights++);
        var fast = tracker.Subscribe(player, 0, 250, PositionChange.Horizontal | PositionChange.Dimension,
            (_, _, changes) => { visits++; last = changes; });
        check(schedule.Count == 1 && schedule.First == 250 && tracker.Count == 1, "shared position deadline");
        pos.X = -0.01;
        schedule.Dispatch(250);
        check(visits == 0, "negative fractional movement stays in block");
        pos.X = 0;
        schedule.Dispatch(500);
        check(visits == 1 && last == (PositionChange.Horizontal | PositionChange.Chunk), "crossing negative chunk edge");
        pos.Y++;
        schedule.Dispatch(750);
        check(visits == 1 && heights == 0, "ignore vertical for horizontal and retain slow sample");
        schedule.Dispatch(2000);
        check(heights == 1 && schedule.First == 2250, "slow observer sees movement once after skipped samples");
        pos.Dimension++;
        schedule.Dispatch(4000);
        check(heights == 2 && visits == 2 && last == PositionChange.Dimension, "dimension change at matching coordinates");
        fast.Dispose();
        check(schedule.First == 6000, "release faster observer");
        slow.Dispose();
        check(schedule.Count == 0 && tracker.Count == 0, "release last position observer");

        var host = new TestHost();
        PositionTracker.Subscription? first = null, second = null;
        first = tracker.Subscribe(host, 0, 100, PositionChange.Vertical, (_, _, _) =>
        {
            first!.Dispose();
            second!.Dispose();
        });
        second = tracker.Subscribe(host, 0, 100, PositionChange.Vertical, (_, _, _) => throw new Exception("removed observer ran"));
        host.Pos.Y++;
        schedule.Dispatch(100);
        check(schedule.Count == 0 && tracker.Count == 0, "removal during position dispatch");
    }
}
