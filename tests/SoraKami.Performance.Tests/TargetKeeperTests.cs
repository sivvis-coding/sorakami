using SoraKami.Performance;

namespace SoraKami.Performance.Tests;

public class TargetKeeperTests
{
    private static FrameStats Going(double fps, double capable) =>
        FrameStats.Empty with { Frames = 200, AvgFps = fps, Low1Fps = fps * .9, CapableFps = capable };

    private static KeeperDecision Repeat(TargetKeeper k, FrameStats s, int times)
    {
        KeeperDecision last = default;
        for (int i = 0; i < times; i++) if ((last = k.Observe(s)).Action != KeeperAction.None) break;
        return last;
    }

    [Fact]
    public void Drops_60_to_40_to_30_when_the_game_cannot_hold_and_stops_there()
    {
        var k = new TargetKeeper(60);
        Assert.Equal(40, Repeat(k, Going(47, 47), 3).Cap);
        Assert.Equal(30, Repeat(k, Going(31, 31), 3).Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(22, 22), 50).Action);
    }

    /// <summary>At 55 the player hardly sees it, and 40 they do.</summary>
    [Fact]
    public void What_nearly_gets_there_is_given_half_a_minute()
    {
        var k = new TargetKeeper(60);
        for (int i = 0; i < 20; i++)
        {
            Assert.Equal(KeeperAction.None, Repeat(k, Going(54, 54), 5).Action); // a heavy place
            Assert.Equal(KeeperAction.None, k.Observe(Going(60, 66)).Action);
        }
        Assert.Equal(40, Repeat(k, Going(54, 54), 6).Cap);
    }

    [Fact]
    public void A_stop_with_power_to_spare_is_not_mended_with_a_lower_limit()
    {
        static FrameStats Stops(double fps, double capable) => Going(fps, capable) with { Low1Fps = 20 };
        var k = new TargetKeeper(60);
        Assert.Equal(KeeperAction.None, Repeat(k, Stops(59, 80), 50).Action);
        Assert.Equal(40, Repeat(k, Stops(57, 60), 6).Cap); // there is nothing to spare: with 40 it may be even
        Assert.Equal(60, Repeat(k, Stops(40, 80), 3).Cap); // nor does it hold it down
    }

    [Fact]
    public void One_that_goes_up_to_come_down_a_few_minutes_later_waits_longer_too()
    {
        var k = new TargetKeeper(60);
        int moves = 0;
        for (int i = 0; i < 12 * 60; i++) // an hour, with a heavy place every four minutes
            if (k.Observe(i % 48 < 12 ? Going(Math.Min(k.Cap!.Value, 46), 46) : Going(k.Cap!.Value, 75)).Action != KeeperAction.None) moves++;
        Assert.InRange(moves, 2, 14); // before it was twice each time: 30
    }

    /// <summary>At 40 it looks as if it could go at 75, and at 60 it goes at 48.</summary>
    [Fact]
    public void Room_that_is_never_real_is_tried_less_and_less()
    {
        var k = new TargetKeeper(60);
        int[] moves = new int[3];
        for (int i = 0; i < 12 * 180; i++) // three hours
            if (k.Observe(k.Cap == 60 ? Going(48, 48) : Going(40, 75)).Action != KeeperAction.None) moves[i / (12 * 60)]++;
        Assert.InRange(moves[0], 3, 20); // it was 34
        Assert.InRange(moves[2], 1, 8); // up and down every quarter of an hour, no more
    }

    [Fact]
    public void After_a_rough_while_a_heavy_moment_does_not_keep_it_down()
    {
        var k = new TargetKeeper(60);
        for (int i = 0; i < 12 * 10; i++) k.Observe(k.Cap == 60 ? Going(48, 48) : Going(40, 75));
        int below = 0;
        for (int i = 0; i < 12 * 60; i++) // an hour with plenty of room but for five seconds every two minutes
        {
            k.Observe(i % 24 == 0 ? Going(Math.Min(k.Cap!.Value, 45), 45) : Going(k.Cap!.Value, 80));
            if (k.Cap < 60) below++;
        }
        Assert.InRange(below, 0, 12 * 25);
    }

    [Fact]
    public void One_bad_moment_changes_nothing()
    {
        var k = new TargetKeeper(60);
        for (int i = 0; i < 20; i++)
            Assert.Equal(KeeperAction.None, k.Observe(i % 3 == 0 ? Going(45, 45) : Going(60, 70)).Action);
    }

    [Fact]
    public void Goes_back_up_only_with_clear_room_and_never_past_the_choice()
    {
        var k = new TargetKeeper(60);
        Repeat(k, Going(47, 47), 3);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(40, 62), 50).Action); // 62 is not enough room for 60
        Assert.Equal(60, Repeat(k, Going(40, 80), 50).Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(60, 200), 50).Action);
    }

    [Fact]
    public void Waits_longer_each_time_going_up_did_not_work()
    {
        var k = new TargetKeeper(60);
        int WindowsToRaise() { int n = 1; while (k.Observe(Going(40, 80)).Action != KeeperAction.Raise) n++; return n; }
        Repeat(k, Going(47, 47), 3);
        int first = WindowsToRaise();
        Repeat(k, Going(47, 47), 3);
        Assert.True(WindowsToRaise() > first);
    }

    [Fact]
    public void No_limit_never_sets_a_cap()
    {
        var k = new TargetKeeper(null);
        Assert.Null(k.Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(20, 20), 30).Action);
    }

    [Theory]
    [InlineData(45, 40)]
    [InlineData(30, 30)]
    [InlineData(25, 25)]
    public void Custom_targets_fall_to_the_next_even_step(int chosen, int expected)
    {
        var k = new TargetKeeper(chosen);
        Assert.Equal(chosen, k.Cap);
        Repeat(k, Going(18, 18), 3);
        Assert.Equal(expected, k.Cap);
    }

    [Theory]
    [InlineData(100, 90)]
    [InlineData(70, 60)]
    [InlineData(44, 40)]
    [InlineData(33, 30)]
    public void From_120_it_goes_straight_to_what_the_game_holds(double fps, int expected)
    {
        var k = new TargetKeeper(120);
        Assert.Equal(expected, Repeat(k, Going(fps, fps), 6).Cap);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(expected, fps), 50).Action);
    }

    /// <summary>What was seen on the handheld: from 120 to 30 in a menu, and minutes to come back once playing.</summary>
    [Theory]
    [InlineData(120, 31, 70, 60)]
    [InlineData(120, 31, 140, 120)]
    [InlineData(60, 33, 80, 60)]
    public void After_a_loading_screen_it_is_back_in_seconds_and_at_once(int chosen, double loading, double playing, int expected)
    {
        var k = new TargetKeeper(chosen);
        Repeat(k, Going(loading, loading), 6);
        Assert.InRange(k.Cap!.Value, 30, 40);
        Assert.Equal((KeeperAction.Raise, expected), (Repeat(k, Going(k.Cap.Value, playing), 3).Action, k.Cap));
        Assert.Equal(KeeperAction.None, Repeat(k, Going(expected, playing), 50).Action);
    }

    /// <summary>As measured in Stellar Blade: 24 FPS while it loads, and then 69 without a limit. Held at 30 it looked as if it could go at 35.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(9)]
    public void After_a_loading_screen_it_is_tried_again_though_the_room_is_not_seen(int loading)
    {
        var k = new TargetKeeper(120);
        for (int i = 0; i < loading; i++) k.Observe(Going(24, 24));
        Assert.Equal(30, k.Cap);
        int below = 0, moves = 0;
        for (int i = 0; i < 12 * 10; i++) // ten minutes
        {
            double fps = Math.Min(k.Cap!.Value, 69);
            if (k.Observe(Going(fps, fps < 69 ? fps * 1.15 : 69)).Action != KeeperAction.None) moves++;
            if (k.Cap < 60) below++;
        }
        Assert.InRange(below, 0, 2);
        Assert.Equal((60, 2), (k.Cap, moves)); // up to see, and down to what it holds
    }

    [Fact]
    public void One_that_is_as_heavy_as_when_it_fell_is_left_alone()
    {
        var k = new TargetKeeper(60);
        Repeat(k, Going(46, 46), 6);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(40, 46), 200).Action);
    }

    [Theory]
    [InlineData(30, 140, .2)] // nothing works hard
    [InlineData(30, 30, .2)] // it waits by itself, and the processor looks busy
    [InlineData(60, 61, .5)]
    public void A_game_that_holds_itself_back_does_not_lower_it(double fps, double capable, double gpu)
    {
        var k = new TargetKeeper(120);
        Assert.Equal(KeeperAction.None, Repeat(k, Going(fps, capable) with { GpuShare = gpu }, 50).Action);
    }

    [Fact]
    public void With_the_graphics_at_their_most_30_sharp_is_all_that_there_is()
    {
        var k = new TargetKeeper(60);
        Assert.Equal(40, Repeat(k, Going(30, 30) with { GpuShare = .98 }, 3).Cap);
    }

    /// <summary>A place where the room is never real must not move the limit all the time.</summary>
    [Fact]
    public void It_does_not_go_up_and_down_all_the_time()
    {
        var k = new TargetKeeper(60);
        int moves = 0;
        for (int i = 0; i < 12 * 30; i++) // half an hour
            if (k.Observe(k.Cap == 60 ? Going(48, 48) : Going(40, 75)).Action != KeeperAction.None) moves++;
        Assert.InRange(moves, 2, 20);
    }
}
