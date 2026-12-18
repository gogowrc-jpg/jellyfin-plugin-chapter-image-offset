using Jellyfin.Plugin.ChapterOffset.Engine;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ChapterOffset.Library;

/// <summary>
/// Applies chapter image offsets after a library scan.
/// </summary>
public sealed class ChapterOffsetPostScanTask : ILibraryPostScanTask
{
    private readonly ChapterImageOffsetService _offsetService;
    private readonly ILogger<ChapterOffsetPostScanTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChapterOffsetPostScanTask"/> class.
    /// </summary>
    public ChapterOffsetPostScanTask(
        ChapterImageOffsetService offsetService,
        ILogger<ChapterOffsetPostScanTask> logger)
    {
        _offsetService = offsetService;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        if (Plugin.Instance?.Configuration.EnablePlugin != true)
        {
            _logger.LogInformation("[ChapterOffset] Post-scan processing skipped because the plugin is disabled.");
            progress.Report(100);
            return;
        }

        _logger.LogInformation("[ChapterOffset] Post-scan processing started.");
        await _offsetService.ProcessLibraryAsync(force: false, progress, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("[ChapterOffset] Post-scan processing completed.");
    }
}
