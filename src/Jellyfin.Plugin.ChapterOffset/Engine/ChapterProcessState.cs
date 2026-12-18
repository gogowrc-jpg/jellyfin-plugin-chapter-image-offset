namespace Jellyfin.Plugin.ChapterOffset.Engine;

/// <summary>
/// Persisted processing state for one library item.
/// </summary>
internal sealed class ChapterProcessState
{
    public int OffsetSeconds { get; set; }

    public long DateModifiedTicks { get; set; }

    public DateTime ProcessedUtc { get; set; }
}
