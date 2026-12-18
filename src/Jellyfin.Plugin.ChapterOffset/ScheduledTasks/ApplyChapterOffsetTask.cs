using Jellyfin.Plugin.ChapterOffset.Engine;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ChapterOffset.ScheduledTasks;

/// <summary>
/// Daily task that applies chapter offsets after the standard Jellyfin extraction task.
/// </summary>
public sealed class ApplyChapterOffsetTask : IScheduledTask
{
    private readonly ChapterImageOffsetService _offsetService;
    private readonly ILogger<ApplyChapterOffsetTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApplyChapterOffsetTask"/> class.
    /// </summary>
    public ApplyChapterOffsetTask(
        ChapterImageOffsetService offsetService,
        ILogger<ApplyChapterOffsetTask> logger)
    {
        _offsetService = offsetService;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Apply Chapter Image Offset";

    /// <inheritdoc />
    public string Key => "ChapterOffsetApply";

    /// <inheritdoc />
    public string Description => "Overwrite chapter images using the configured capture offset.";

    /// <inheritdoc />
    public string Category => "Chapter Image Offset";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (Plugin.Instance?.Configuration.EnablePlugin != true)
        {
            _logger.LogInformation("[ChapterOffset] Scheduled apply task skipped because the plugin is disabled.");
            progress.Report(100);
            return Task.CompletedTask;
        }

        _logger.LogInformation("[ChapterOffset] Scheduled apply task started.");
        return _offsetService.ProcessLibraryAsync(force: false, progress, cancellationToken);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(3).Ticks,
            MaxRuntimeTicks = TimeSpan.FromHours(4).Ticks
        };
    }
}
