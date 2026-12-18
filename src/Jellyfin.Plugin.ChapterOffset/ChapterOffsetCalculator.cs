namespace Jellyfin.Plugin.ChapterOffset;

/// <summary>
/// Result of deciding where a chapter image should be captured.
/// </summary>
internal readonly record struct CaptureDecision(bool ShouldExtract, long CaptureTicks, string Reason);

/// <summary>
/// Pure timestamp calculations for chapter image offsets.
/// </summary>
internal static class ChapterOffsetCalculator
{
    /// <summary>
    /// Minimum allowed offset in seconds.
    /// </summary>
    public const int MinOffsetSeconds = 0;

    /// <summary>
    /// Maximum allowed offset in seconds.
    /// </summary>
    public const int MaxOffsetSeconds = 120;

    /// <summary>
    /// Default offset in seconds.
    /// </summary>
    public const int DefaultOffsetSeconds = 10;

    /// <summary>
    /// Standard Jellyfin first-chapter capture offset used to avoid black frames.
    /// </summary>
    public static readonly long FirstChapterTicks = TimeSpan.FromSeconds(15).Ticks;

    /// <summary>
    /// Minimum average chapter duration used by standard Jellyfin extraction.
    /// </summary>
    public static readonly long MinimumAverageChapterDurationTicks = TimeSpan.FromSeconds(1).Ticks;

    /// <summary>
    /// Clamps an offset into the supported range.
    /// </summary>
    /// <param name="offsetSeconds">Requested offset.</param>
    /// <returns>Clamped offset.</returns>
    public static int ClampOffset(int offsetSeconds)
        => Math.Clamp(offsetSeconds, MinOffsetSeconds, MaxOffsetSeconds);

    /// <summary>
    /// Converts whole seconds to ticks without floating-point math.
    /// </summary>
    /// <param name="seconds">Seconds.</param>
    /// <returns>Ticks.</returns>
    public static long SecondsToTicks(int seconds)
        => seconds * TimeSpan.TicksPerSecond;

    /// <summary>
    /// Returns true when standard Jellyfin would skip extraction because chapters are too short.
    /// </summary>
    /// <param name="startPositionTicks">Chapter start positions in order.</param>
    /// <returns>True when extraction should be skipped.</returns>
    public static bool ShouldSkipForShortChapters(IReadOnlyList<long> startPositionTicks)
    {
        if (startPositionTicks.Count < 2)
        {
            return false;
        }

        long sum = 0;
        for (var i = 1; i < startPositionTicks.Count; i++)
        {
            sum += startPositionTicks[i] - startPositionTicks[i - 1];
        }

        var average = sum / startPositionTicks.Count;
        return average < MinimumAverageChapterDurationTicks;
    }

    /// <summary>
    /// Decides the capture timestamp for one chapter.
    /// </summary>
    /// <param name="chapterStartTicks">Chapter start ticks.</param>
    /// <param name="nextChapterStartTicks">Next chapter start ticks, or runtime for the last chapter.</param>
    /// <param name="runtimeTicks">Video runtime ticks.</param>
    /// <param name="offsetSeconds">Configured offset in seconds.</param>
    /// <param name="isFirstChapter">True when this is the first chapter.</param>
    /// <param name="isLastChapter">True when this is the last chapter.</param>
    /// <returns>Capture decision.</returns>
    public static CaptureDecision DecideCapture(
        long chapterStartTicks,
        long nextChapterStartTicks,
        long runtimeTicks,
        int offsetSeconds,
        bool isFirstChapter,
        bool isLastChapter)
    {
        if (runtimeTicks <= 0)
        {
            return new CaptureDecision(false, 0, "runtime is missing");
        }

        if (chapterStartTicks >= runtimeTicks)
        {
            return new CaptureDecision(false, 0, "chapter starts at or after runtime");
        }

        var clampedOffset = ClampOffset(offsetSeconds);
        long captureTicks;

        if (clampedOffset == 0)
        {
            captureTicks = isFirstChapter && chapterStartTicks == 0
                ? Math.Min(FirstChapterTicks, runtimeTicks)
                : chapterStartTicks;
        }
        else
        {
            captureTicks = chapterStartTicks + SecondsToTicks(clampedOffset);
        }

        var upperBound = isLastChapter ? runtimeTicks : nextChapterStartTicks;
        if (!isLastChapter && captureTicks >= nextChapterStartTicks)
        {
            return new CaptureDecision(false, captureTicks, "capture time reaches the next chapter");
        }

        if (captureTicks >= runtimeTicks)
        {
            if (!isLastChapter && captureTicks >= upperBound)
            {
                return new CaptureDecision(false, captureTicks, "capture time reaches the next chapter");
            }

            captureTicks = runtimeTicks > TimeSpan.TicksPerMillisecond
                ? runtimeTicks - TimeSpan.TicksPerMillisecond
                : 0;
        }

        if (captureTicks < 0)
        {
            captureTicks = 0;
        }

        return new CaptureDecision(true, captureTicks, "ok");
    }
}
