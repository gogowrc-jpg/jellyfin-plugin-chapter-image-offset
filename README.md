# Chapter Image Offset

![GitHub all releases](https://img.shields.io/github/downloads/gogowrc-jpg/jellyfin-plugin-chapter-image-offset/total)

Jellyfin plugin that captures chapter thumbnails a configurable number of seconds after each chapter start.

Chapter start times, chapter names, media files, posters, and backdrops are left unchanged.

Japanese documentation: [README.ja.md](README.ja.md)

## Why this exists

Jellyfin's standard chapter image extraction still runs. Chapters after the first are captured at their exact start time, so a fade-in or a cut from black often produces a black image. The first chapter is a special case and is captured 15 seconds in when it starts at 0.

This plugin keeps Jellyfin's standard chapter image paths and overwrites those files with frames taken at:

```text
capture time = chapter start + offset seconds
```

The playback UI continues to use Jellyfin's normal chapter image API. No client changes are required.

## Requirements

- Jellyfin Server 12.4
- .NET 10
- Plugin ABI `12.0.0.0`

Jellyfin 10.11.x is not supported.

## Install from this repository

1. In Jellyfin, open **Dashboard → Plugins → Repositories**.
2. Add this repository URL:

```text
https://raw.githubusercontent.com/gogowrc-jpg/jellyfin-plugin-chapter-image-offset/main/manifest.json
```

3. Open **Catalog**, install **Chapter Image Offset**, and restart Jellyfin.

## Manual install

1. Download `ChapterImageOffset_1.0.8.0.zip` from the [latest release](https://github.com/gogowrc-jpg/jellyfin-plugin-chapter-image-offset/releases).
2. Stop Jellyfin.
3. Extract the archive into the plugins directory so that `Jellyfin.Plugin.ChapterOffset.dll` and `meta.json` are inside a plugin folder.
4. Start Jellyfin.

Official Docker images use `/config/plugins`. LinuxServer images use `/config/data/plugins`.

## Settings

1. Open **Dashboard → Plugins → Chapter Image Offset**.
2. Set **Offset seconds** from 0 to 120. The field shows the currently saved value, including when the plugin is disabled. On first start that value is 10.
3. Click **Save**. The page shows **Saved** after a successful save.
4. Turn **Enable** on or off. The toggle is saved immediately.

The settings page follows the Jellyfin display language. Japanese is used when that language is Japanese. Every other language uses English.

When the toggle is off, this plugin does not create or overwrite chapter images. The saved offset remains visible and can still be changed. Jellyfin's own chapter image extraction still runs. Scheduled tasks remain listed, but they exit immediately while the plugin is disabled.

Chapter image extraction must also be enabled in the library settings.

### Capture rules

- Offset `0` matches standard Jellyfin behavior, including the 15-second capture for a first chapter that starts at 0.
- If the capture time reaches the next chapter, that chapter is skipped and the existing image is kept.
- The last chapter is clamped so the capture time stays inside the runtime.

Changing the offset does not rewrite existing images by itself. Run the scheduled task **Regenerate Chapter Offset Images**.

New or updated items are handled by:

- post-scan processing after a library scan
- the daily **Apply Chapter Image Offset** task at 03:00
- library add/update monitoring

The standard **Extract Chapter Images** task runs at 02:00.

## Build

.NET 10 SDK is required.

```bash
dotnet build Jellyfin.Plugin.ChapterOffset.sln -c Release
./scripts/package.sh
```

## Uninstall

1. Stop Jellyfin.
2. Remove the plugin folder.
3. Optionally remove `plugins/configurations/Jellyfin.Plugin.ChapterOffset.xml`.
4. Start Jellyfin.

Uninstalling does not change media files or chapter times. Overwritten JPEG files remain in the metadata folder. To restore standard start-time images, delete the item's `chapters` images and run **Extract Chapter Images**.

## Limitations

- Standard extraction cannot be disabled through a supported plugin hook, so a start-time image may appear briefly before the offset image replaces it.
- If a chapter is skipped because the capture time reaches the next chapter, the existing start-time image is kept.
- This release targets Jellyfin 12.4 only.

## Donate

If you like this plugin, you can support it through PayPal:

https://paypal.me/gogowrc

## License

MIT License. See [LICENSE](LICENSE).

You may use, modify, and redistribute this plugin. If you publish a derivative, keep the copyright notice and license text so the original project remains identifiable.
