using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.ChapterOffset.Configuration;

/// <summary>
/// Plugin configuration persisted by Jellyfin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PluginConfiguration"/> class.
    /// </summary>
    public PluginConfiguration()
    {
        EnablePlugin = true;
        OffsetSeconds = ChapterOffsetCalculator.DefaultOffsetSeconds;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the plugin is enabled.
    /// </summary>
    public bool EnablePlugin { get; set; }

    /// <summary>
    /// Gets or sets the capture offset in seconds.
    /// </summary>
    public int OffsetSeconds { get; set; }
}
