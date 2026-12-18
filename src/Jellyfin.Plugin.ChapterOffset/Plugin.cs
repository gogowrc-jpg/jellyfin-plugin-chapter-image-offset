using System.Globalization;
using Jellyfin.Plugin.ChapterOffset.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.ChapterOffset;

/// <summary>
/// Chapter Image Offset plugin entry point.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    private readonly ILogger<Plugin> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Application paths.</param>
    /// <param name="xmlSerializer">XML serializer.</param>
    /// <param name="logger">Logger.</param>
    public Plugin(
        IApplicationPaths applicationPaths,
        IXmlSerializer xmlSerializer,
        ILogger<Plugin> logger)
        : base(applicationPaths, xmlSerializer)
    {
        _logger = logger;
        Instance = this;
        ConfigurationChanged += OnConfigurationChanged;

        _logger.LogInformation(
            "[ChapterOffset] Plugin started. Enabled={Enabled}, Offset={Offset} seconds",
            Configuration.EnablePlugin,
            ChapterOffsetCalculator.ClampOffset(Configuration.OffsetSeconds));
    }

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Chapter Image Offset";

    /// <inheritdoc />
    public override string Description => "Capture chapter images at a configured offset after each chapter start.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("a8f4c2e1-6b39-4d70-9c15-2e8a7f4b1d63");

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                DisplayName = Name,
                EnableInMainMenu = true,
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace)
            }
        ];
    }

    /// <inheritdoc />
    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        if (configuration is PluginConfiguration pluginConfiguration)
        {
            pluginConfiguration.OffsetSeconds = ChapterOffsetCalculator.ClampOffset(pluginConfiguration.OffsetSeconds);
            _logger.LogInformation(
                "[ChapterOffset] Saving configuration. Enabled={Enabled}, Offset={Offset} seconds",
                pluginConfiguration.EnablePlugin,
                pluginConfiguration.OffsetSeconds);
        }

        base.UpdateConfiguration(configuration);
    }

    private void OnConfigurationChanged(object? sender, BasePluginConfiguration configuration)
    {
        if (configuration is not PluginConfiguration pluginConfiguration)
        {
            return;
        }

        _logger.LogInformation(
            "[ChapterOffset] Configuration changed. Enabled={Enabled}, Offset={Offset} seconds",
            pluginConfiguration.EnablePlugin,
            pluginConfiguration.OffsetSeconds);
    }
}
