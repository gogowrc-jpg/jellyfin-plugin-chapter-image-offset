using Jellyfin.Plugin.ChapterOffset.ScheduledTasks;
using MediaBrowser.Common.Api;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.ChapterOffset.Api;

/// <summary>
/// Admin API used by the plugin configuration page.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("ChapterOffset")]
public sealed class ChapterOffsetController : ControllerBase
{
    private readonly ITaskManager _taskManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChapterOffsetController"/> class.
    /// </summary>
    public ChapterOffsetController(ITaskManager taskManager)
    {
        _taskManager = taskManager;
    }

    /// <summary>
    /// Queues regeneration of existing chapter images.
    /// </summary>
    [HttpPost("Regenerate")]
    public ActionResult Regenerate()
    {
        _taskManager.CancelIfRunningAndQueue<RegenerateChapterImagesTask>();
        return Accepted();
    }
}
