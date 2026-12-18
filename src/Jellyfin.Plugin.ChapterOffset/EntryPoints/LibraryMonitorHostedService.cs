using Jellyfin.Plugin.ChapterOffset.Engine;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ChapterOffset.EntryPoints;

/// <summary>
/// Applies chapter offsets when videos are added or updated outside a full library scan.
/// </summary>
public sealed class LibraryMonitorHostedService : IHostedService, IDisposable
{
    private readonly ILibraryManager _libraryManager;
    private readonly ChapterImageOffsetService _offsetService;
    private readonly ILogger<LibraryMonitorHostedService> _logger;
    private readonly CancellationTokenSource _stopping = new();
    private int _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="LibraryMonitorHostedService"/> class.
    /// </summary>
    public LibraryMonitorHostedService(
        ILibraryManager libraryManager,
        ChapterImageOffsetService offsetService,
        ILogger<LibraryMonitorHostedService> logger)
    {
        _libraryManager = libraryManager;
        _offsetService = offsetService;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded += OnItemChanged;
        _libraryManager.ItemUpdated += OnItemChanged;
        _logger.LogInformation("[ChapterOffset] Library monitor started.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded -= OnItemChanged;
        _libraryManager.ItemUpdated -= OnItemChanged;
        _stopping.Cancel();
        _logger.LogInformation("[ChapterOffset] Library monitor stopped.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _stopping.Dispose();
    }

    private void OnItemChanged(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is not Video video)
        {
            return;
        }

        if (Plugin.Instance?.Configuration.EnablePlugin != true)
        {
            return;
        }

        _ = ProcessVideoSafeAsync(video);
    }

    private async Task ProcessVideoSafeAsync(Video video)
    {
        try
        {
            await _offsetService.ProcessVideoAsync(video, force: false, _stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Server is shutting down.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ChapterOffset] Failed processing updated item {Name}", video.Name);
        }
    }
}
