using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.ChapterOffset.Configuration;
using MediaBrowser.Controller.Chapters;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.IO;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using MediaBrowser.Model.MediaInfo;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ChapterOffset.Engine;

/// <summary>
/// Extracts offset chapter images and stores them using Jellyfin's standard paths.
/// </summary>
public sealed class ChapterImageOffsetService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly ILibraryManager _libraryManager;
    private readonly IChapterManager _chapterManager;
    private readonly IPathManager _pathManager;
    private readonly IMediaEncoder _mediaEncoder;
    private readonly IFileSystem _fileSystem;
    private readonly ILogger<ChapterImageOffsetService> _logger;
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _itemLocks = new();
    private readonly SemaphoreSlim _extractLock = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="ChapterImageOffsetService"/> class.
    /// </summary>
    public ChapterImageOffsetService(
        ILibraryManager libraryManager,
        IChapterManager chapterManager,
        IPathManager pathManager,
        IMediaEncoder mediaEncoder,
        IFileSystem fileSystem,
        ILogger<ChapterImageOffsetService> logger)
    {
        _libraryManager = libraryManager;
        _chapterManager = chapterManager;
        _pathManager = pathManager;
        _mediaEncoder = mediaEncoder;
        _fileSystem = fileSystem;
        _logger = logger;
    }

    /// <summary>
    /// Processes every eligible video in the library sequentially.
    /// </summary>
    public async Task ProcessLibraryAsync(bool force, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var configuration = GetConfiguration();
        if (!configuration.EnablePlugin)
        {
            _logger.LogInformation("[ChapterOffset] Plugin is disabled. Skipping library processing.");
            progress?.Report(100);
            return;
        }

        var videos = _libraryManager.GetItemList(new InternalItemsQuery
        {
            MediaTypes = [MediaType.Video],
            IsFolder = false,
            Recursive = true,
            DtoOptions = new DtoOptions(false)
            {
                EnableImages = false
            },
            SourceTypes = [SourceType.Library],
            IsVirtualItem = false,
            IncludeOwnedItems = true
        }).OfType<Video>().ToList();

        _logger.LogInformation(
            "[ChapterOffset] Library processing started. Videos={Count}, Offset={Offset} seconds, Force={Force}",
            videos.Count,
            configuration.OffsetSeconds,
            force);

        var completed = 0;
        var succeeded = 0;
        var failed = 0;

        foreach (var video in videos)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = await ProcessVideoAsync(video, force, cancellationToken).ConfigureAwait(false);
                if (result)
                {
                    succeeded++;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failed++;
                _logger.LogError(ex, "[ChapterOffset] Failed processing {Name} ({Path})", video.Name, video.Path);
            }

            completed++;
            if (videos.Count > 0)
            {
                progress?.Report(100d * completed / videos.Count);
            }
        }

        _logger.LogInformation(
            "[ChapterOffset] Library processing completed. Succeeded={Succeeded}, Failed={Failed}, Total={Total}",
            succeeded,
            failed,
            videos.Count);
        progress?.Report(100);
    }

    /// <summary>
    /// Processes a single video.
    /// </summary>
    /// <returns>True when processing finished without extraction failures.</returns>
    public async Task<bool> ProcessVideoAsync(Video video, bool force, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(video);

        var configuration = GetConfiguration();
        if (!configuration.EnablePlugin)
        {
            _logger.LogDebug("[ChapterOffset] Plugin is disabled. Skipping {Name}.", video.Name);
            return true;
        }

        var itemLock = _itemLocks.GetOrAdd(video.Id, static _ => new SemaphoreSlim(1, 1));
        await itemLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ProcessVideoCoreAsync(video, configuration, force, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            itemLock.Release();
        }
    }

    private async Task<bool> ProcessVideoCoreAsync(
        Video video,
        PluginConfiguration configuration,
        bool force,
        CancellationToken cancellationToken)
    {
        var libraryOptions = _libraryManager.GetLibraryOptions(video);
        if (!IsEligible(video, libraryOptions))
        {
            return true;
        }

        var chapters = _chapterManager.GetChapters(video.Id);
        if (chapters.Count == 0)
        {
            _logger.LogDebug("[ChapterOffset] {Name}: no chapters, skipping.", video.Name);
            return true;
        }

        var startTicks = chapters.Select(c => c.StartPositionTicks).ToArray();
        if (ChapterOffsetCalculator.ShouldSkipForShortChapters(startTicks))
        {
            _logger.LogInformation(
                "[ChapterOffset] {Name}: average chapter duration is below 1 second, skipping.",
                video.Name);
            return true;
        }

        if (!force && IsAlreadyProcessed(video, configuration.OffsetSeconds, chapters))
        {
            _logger.LogDebug("[ChapterOffset] {Name}: already processed for the current offset.", video.Name);
            return true;
        }

        var runtimeTicks = video.RunTimeTicks ?? 0;
        _logger.LogInformation("[ChapterOffset] Movie: {Name}", video.Name);
        _logger.LogInformation("[ChapterOffset] Chapters: {Count}", chapters.Count);
        _logger.LogInformation("[ChapterOffset] Offset: {Offset} seconds", configuration.OffsetSeconds);

        var success = true;
        var changesMade = false;
        var workingChapters = chapters.Select(CloneChapter).ToList();

        for (var i = 0; i < workingChapters.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chapter = workingChapters[i];
            var isFirst = i == 0;
            var isLast = i == workingChapters.Count - 1;
            var nextStart = isLast ? runtimeTicks : workingChapters[i + 1].StartPositionTicks;
            var decision = ChapterOffsetCalculator.DecideCapture(
                chapter.StartPositionTicks,
                nextStart,
                runtimeTicks,
                configuration.OffsetSeconds,
                isFirst,
                isLast);

            _logger.LogInformation(
                "[ChapterOffset] Chapter {Index}: {Start}",
                i + 1,
                FormatTicks(chapter.StartPositionTicks));

            if (!decision.ShouldExtract)
            {
                _logger.LogInformation(
                    "[ChapterOffset] Chapter {Index}: skipped ({Reason}). Existing image kept.",
                    i + 1,
                    decision.Reason);
                continue;
            }

            _logger.LogInformation("[ChapterOffset] Capture: {Capture}", FormatTicks(decision.CaptureTicks));

            var destinationPath = _pathManager.GetChapterImagePath(video, chapter.StartPositionTicks);
            var extracted = await ExtractAndReplaceAsync(video, destinationPath, decision.CaptureTicks, cancellationToken)
                .ConfigureAwait(false);

            if (!extracted)
            {
                success = false;
                _logger.LogError(
                    "[ChapterOffset] Image extraction failed for {Name} chapter {Index}. Existing image kept.",
                    video.Name,
                    i + 1);
                continue;
            }

            chapter.ImagePath = destinationPath;
            chapter.ImageDateModified = _fileSystem.GetLastWriteTimeUtc(destinationPath);
            changesMade = true;
            _logger.LogInformation("[ChapterOffset] Image extraction completed.");
        }

        if (changesMade)
        {
            _chapterManager.SaveChapters(video, workingChapters);
        }

        if (success)
        {
            SaveState(video, configuration.OffsetSeconds);
        }

        return success;
    }

    private async Task<bool> ExtractAndReplaceAsync(
        Video video,
        string destinationPath,
        long captureTicks,
        CancellationToken cancellationToken)
    {
        await _extractLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? tempFile = null;
        var stagingPath = destinationPath + ".chapteroffset.tmp";

        try
        {
            var directoryPath = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            var videoStream = video.GetDefaultVideoStream();
            if (videoStream is null)
            {
                _logger.LogError("[ChapterOffset] No default video stream for {Name}", video.Name);
                return false;
            }

            var mediaSource = new MediaSourceInfo
            {
                VideoType = video.VideoType,
                IsoType = video.IsoType,
                Protocol = video.PathProtocol ?? MediaProtocol.File
            };

            tempFile = await _mediaEncoder.ExtractVideoImage(
                    video.Path,
                    video.Container,
                    mediaSource,
                    videoStream,
                    video.Video3DFormat,
                    TimeSpan.FromTicks(captureTicks),
                    cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrEmpty(tempFile) || !_fileSystem.FileExists(tempFile))
            {
                _logger.LogError("[ChapterOffset] FFmpeg did not produce an image for {Name}", video.Name);
                return false;
            }

            File.Copy(tempFile, stagingPath, true);

            if (File.Exists(destinationPath))
            {
                File.Replace(stagingPath, destinationPath, destinationBackupFileName: null);
            }
            else
            {
                File.Move(stagingPath, destinationPath);
            }

            _logger.LogInformation("[ChapterOffset] Image saved: {Path}", destinationPath);
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[ChapterOffset] FFmpeg execution failed for {Name} at {Path}", video.Name, video.Path);
            return false;
        }
        finally
        {
            TryDelete(stagingPath);
            if (!string.IsNullOrEmpty(tempFile))
            {
                TryDelete(tempFile);
            }

            _extractLock.Release();
        }
    }

    private bool IsAlreadyProcessed(Video video, int offsetSeconds, IReadOnlyList<ChapterInfo> chapters)
    {
        var state = LoadState(video.Id);
        if (state is null
            || state.OffsetSeconds != offsetSeconds
            || state.DateModifiedTicks != video.DateModified.Ticks)
        {
            return false;
        }

        foreach (var chapter in chapters)
        {
            if (string.IsNullOrEmpty(chapter.ImagePath) || !_fileSystem.FileExists(chapter.ImagePath))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsEligible(Video video, LibraryOptions? libraryOptions)
    {
        if (video.IsPlaceHolder || video.IsShortcut || !video.IsCompleteMedia)
        {
            return false;
        }

        if (libraryOptions is null || !libraryOptions.EnableChapterImageExtraction)
        {
            return false;
        }

        return video.DefaultVideoStreamIndex.HasValue;
    }

    private PluginConfiguration GetConfiguration()
    {
        var configuration = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        configuration.OffsetSeconds = ChapterOffsetCalculator.ClampOffset(configuration.OffsetSeconds);
        return configuration;
    }

    private ChapterProcessState? LoadState(Guid itemId)
    {
        var path = GetStatePath(itemId);
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<ChapterProcessState>(json);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[ChapterOffset] Failed to read state for {ItemId}", itemId);
            return null;
        }
    }

    private void SaveState(Video video, int offsetSeconds)
    {
        var path = GetStatePath(video.Id);
        if (path is null)
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var state = new ChapterProcessState
            {
                OffsetSeconds = offsetSeconds,
                DateModifiedTicks = video.DateModified.Ticks,
                ProcessedUtc = DateTime.UtcNow
            };

            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(state, JsonOptions));
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[ChapterOffset] Failed to save state for {Name}", video.Name);
        }
    }

    private static string? GetStatePath(Guid itemId)
    {
        var dataFolder = Plugin.Instance?.DataFolderPath;
        if (string.IsNullOrEmpty(dataFolder))
        {
            return null;
        }

        return Path.Combine(dataFolder, "state", itemId.ToString("N", CultureInfo.InvariantCulture) + ".json");
    }

    private static ChapterInfo CloneChapter(ChapterInfo chapter)
    {
        return new ChapterInfo
        {
            StartPositionTicks = chapter.StartPositionTicks,
            Name = chapter.Name,
            ImagePath = chapter.ImagePath,
            ImageDateModified = chapter.ImageDateModified,
            ImageTag = chapter.ImageTag
        };
    }

    private static string FormatTicks(long ticks)
        => TimeSpan.FromTicks(ticks).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

    private void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                _fileSystem.DeleteFile(path);
            }
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "[ChapterOffset] Failed to delete temporary file {Path}", path);
        }
    }
}
