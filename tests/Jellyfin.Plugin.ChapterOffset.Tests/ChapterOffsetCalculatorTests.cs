using Jellyfin.Plugin.ChapterOffset;
using Xunit;

namespace Jellyfin.Plugin.ChapterOffset.Tests;

public class ChapterOffsetCalculatorTests
{
    [Fact]
    public void ClampOffset_RestrictsRange()
    {
        Assert.Equal(0, ChapterOffsetCalculator.ClampOffset(-5));
        Assert.Equal(10, ChapterOffsetCalculator.ClampOffset(10));
        Assert.Equal(120, ChapterOffsetCalculator.ClampOffset(999));
    }

    [Fact]
    public void OffsetZero_FirstChapter_UsesFifteenSeconds()
    {
        var runtime = TimeSpan.FromMinutes(90).Ticks;
        var decision = ChapterOffsetCalculator.DecideCapture(0, TimeSpan.FromMinutes(5).Ticks, runtime, 0, true, false);

        Assert.True(decision.ShouldExtract);
        Assert.Equal(TimeSpan.FromSeconds(15).Ticks, decision.CaptureTicks);
    }

    [Fact]
    public void OffsetTen_AddsTenSeconds()
    {
        var runtime = TimeSpan.FromMinutes(90).Ticks;
        var start = TimeSpan.FromMinutes(5).Ticks;
        var next = TimeSpan.FromMinutes(10).Ticks;
        var decision = ChapterOffsetCalculator.DecideCapture(start, next, runtime, 10, false, false);

        Assert.True(decision.ShouldExtract);
        Assert.Equal(start + TimeSpan.FromSeconds(10).Ticks, decision.CaptureTicks);
    }

    [Fact]
    public void CaptureReachingNextChapter_IsSkipped()
    {
        var runtime = TimeSpan.FromMinutes(90).Ticks;
        var start = TimeSpan.FromMinutes(5).Ticks;
        var next = start + TimeSpan.FromSeconds(8).Ticks;
        var decision = ChapterOffsetCalculator.DecideCapture(start, next, runtime, 10, false, false);

        Assert.False(decision.ShouldExtract);
    }

    [Fact]
    public void LastChapter_ClampsToRuntime()
    {
        var runtime = TimeSpan.FromMinutes(10).Ticks;
        var start = runtime - TimeSpan.FromSeconds(3).Ticks;
        var decision = ChapterOffsetCalculator.DecideCapture(start, runtime, runtime, 10, false, true);

        Assert.True(decision.ShouldExtract);
        Assert.True(decision.CaptureTicks < runtime);
    }

    [Fact]
    public void ShortAverageChapters_AreSkipped()
    {
        var starts = new long[] { 0, TimeSpan.FromMilliseconds(400).Ticks, TimeSpan.FromMilliseconds(800).Ticks };
        Assert.True(ChapterOffsetCalculator.ShouldSkipForShortChapters(starts));
    }
}
