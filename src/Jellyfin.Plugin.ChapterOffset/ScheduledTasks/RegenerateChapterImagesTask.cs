using Jellyfin.Plugin.ChapterOffset.Engine;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ChapterOffset.ScheduledTasks;

/// <summary>
/// Regenerates existing chapter images with the current offset.
/// </summary>
public sealed class RegenerateChapterImagesTask : IScheduledTask
{
    private readonly ChapterImageOffsetService _offsetService;
    private readonly ILogger<RegenerateChapterImagesTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegenerateChapterImagesTask"/> class.
    /// </summary>
    public RegenerateChapterImagesTask(
        ChapterImageOffsetService offsetService,
        ILogger<RegenerateChapterImagesTask> logger)
    {
        _offsetService = offsetService;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Regenerate Chapter Offset Images";

    /// <inheritdoc />
    public string Key => "ChapterOffsetRegenerate";

    /// <inheritdoc />
    public string Description => "Re-extract existing chapter images using the current offset.";

    /// <inheritdoc />
    public string Category => "Chapter Image Offset";

    /// <inheritdoc />
    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (Plugin.Instance?.Configuration.EnablePlugin != true)
        {
            _logger.LogInformation("[ChapterOffset] Regeneration skipped because the plugin is disabled.");
            progress.Report(100);
            return Task.CompletedTask;
        }

        _logger.LogInformation("[ChapterOffset] Regeneration started.");
        return _offsetService.ProcessLibraryAsync(force: true, progress, cancellationToken);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
        => [];
}
