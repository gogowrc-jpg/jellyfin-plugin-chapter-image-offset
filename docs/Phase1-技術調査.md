# Phase 1 技術調査報告

**プロジェクト:** Jellyfin Chapter Image Offset（仮称 ChapterOffset）  
**調査日:** 2026-12-19  
**調査対象ソース:** [jellyfin/jellyfin v12.4](https://github.com/jellyfin/jellyfin/tree/v12.4)  
**状態:** 方式確定済み。DI 差し替えは不採用。後処理上書き方式で実装済み。

---

## 0. 対象バージョン

| 項目 | 結果 |
|---|---|
| この開発マシン上の Jellyfin | 未検出（Docker / jellyfin CLI / ローカルサーバーなし） |
| 公式最新安定版 | **Jellyfin Server 12.4**（2026-10-26 公開、.NET 10.0.14） |
| TrueNAS SCALE Community カタログ | App Version **12.4**（アプリ版 1.3.27、2026-12-04 更新） |
| プラグイン ABI | `targetAbi: 12.0.0.0` / `net10.0` / NuGet `Jellyfin.Controller` `Jellyfin.Model` 12.4.0 |
| 10.11.x 互換 | 不可。10.11 は net9.0 / ABI 10.11.0.0。単一 DLL では両系統をロードできない |

**確定:** 実機は TrueNAS SCALE 上の Jellyfin **12.4**。以降の調査・実装対象は 12.4 とする。

公式プラグインテンプレート（master）はまだ `net9.0` / `10.11.0.0` のまま。12.x 向けにはテンプレートの構成を参考にしつつ、ターゲットを `net10.0` と ABI `12.0.0.0` に合わせる。

---

## 1. 標準処理の呼び出し経路

`IChapterManager` の実装は `Emby.Server.Implementations.Chapters.ChapterManager`。DI では `ApplicationHost.RegisterServices` が次を登録する。

```csharp
serviceCollection.AddSingleton<IChapterManager, ChapterManager>();
```

`RefreshChapterImages` の呼び出し元は、v12.4 ソース上で次の 2 箇所。

### 1-1. ライブラリスキャン / メタデータ更新

`MediaBrowser.Providers.MediaInfo.FFProbeVideoInfo.Fetch`

- `MetadataRefreshMode` が `FullRefresh` または `Default` のとき実行
- ダミーチャプター生成（設定 `DummyChapterDuration > 0` かつチャプター数 ≤ 1）の後
- `libraryOptions.ExtractChapterImagesDuringLibraryScan` が true のときだけ画像抽出
- `RefreshChapterImages(..., extractDuringScan, saveChapters: false, ...)`
- 直後に `_chapterManager.SaveChapters(video, chapters)` を呼ぶ

### 1-2. 定期タスク

`Emby.Server.Implementations.ScheduledTasks.Tasks.ChapterImagesTask`

- タスクキー: `RefreshChapterImages`
- 既定トリガー: 毎日 02:00、最大実行 4 時間
- ライブラリ内の全 Video を順に処理
- 失敗履歴 `cache/chapter-failures.txt` にある動画は `extract=false`
- `RefreshChapterImages(..., extract, saveChapters: true, ...)`

ライブラリ設定で「ライブラリスキャン中にチャプター画像を抽出」がオフの場合、スキャン時点では画像を作らず、この定期タスクが後から抽出する。

---

## 2. 画像抽出処理の実装箇所

`ChapterManager.RefreshChapterImages`（v12.4）の要点。

1. チャプターが 0 件なら何もしない
2. 抽出可否 `IsEligibleForChapterImageExtraction`
   - PlaceHolder / Shortcut / 未完了メディアは除外
   - ライブラリ設定 `EnableChapterImageExtraction` が必須
   - `DefaultVideoStreamIndex` が必要
3. チャプターが 2 件以上で、平均間隔が 1 秒未満なら抽出をスキップ
4. `StartPositionTicks >= RunTimeTicks` のチャプター以降は打ち切り
5. 保存先パスは `_pathManager.GetChapterImagePath(video, chapter.StartPositionTicks)`
6. **そのパスのファイルが既に存在するなら再抽出しない**
7. 抽出時刻
   - 先頭チャプターかつ `StartPositionTicks == 0` のとき: `min(15秒, 再生時間)`
   - それ以外: チャプター開始時刻そのもの
8. `_encoder.ExtractVideoImage(...)` で一時ファイルを作り、保存先へ `File.Copy(..., overwrite: true)`
9. `chapter.ImagePath` と `chapter.ImageDateModified` を更新
10. `saveChapters && changesMade` なら `SaveChapters`
11. 参照されなくなった画像ファイルを削除

抽出本体は `MediaBrowser.MediaEncoding.Encoder.MediaEncoder.ExtractVideoImage`。

- 出力は JPEG（`ImageFormat.Jpg`）
- 解像度はサーバー設定 `ChapterImageResolution`（Match Source なら `-s` なし）
- `-ss` に `GetTimeParameter`（`hh:mm:ss.fff`）を使う
- I-frame 抽出に失敗すると通常抽出へフォールバック
- 一時ファイルは `ApplicationPaths.TempDirectory` 配下

FFmpeg パスは `IMediaEncoder.EncoderPath`。公式 Docker では環境変数 `JELLYFIN_FFMPEG=/usr/lib/jellyfin-ffmpeg/ffmpeg`。プラグインがパスを固定する必要はない。`IMediaEncoder.ExtractVideoImage` を呼べば、Jellyfin が使っている FFmpeg・解像度・フィルタがそのまま適用される。

---

## 3. 画像の保存先と命名規則

`PathManager`（v12.4）:

```csharp
GetChapterImageFolderPath(item)
  => Path.Combine(item.GetInternalMetadataPath(), "chapters");

GetChapterImagePath(item, chapterPositionTicks)
  => "{item.DateModified.Ticks}_{chapterPositionTicks}.jpg"
     を上記フォルダへ結合
```

`BaseItem.GetInternalMetadataPath()`:

```
{InternalMetadataPath}/library/{Id の先頭2文字}/{Id:N}/
```

公式 Docker の既定:

```
/config/metadata/library/{id[0:2]}/{id:N}/chapters/{DateModified.Ticks}_{StartPositionTicks}.jpg
```

ファイル名の ticks は **チャプター開始時刻** であり、実際の抽出時刻ではない。オフセット後のフレームを保存しても、ファイル名は開始時刻のままにする必要がある。

クライアントへの配信:

- `BaseItem.GetImageInfo(ImageType.Chapter, index)` が `ChapterManager.GetChapter` の `ImagePath` / `ImageDateModified` を返す
- API: `GET /Items/{itemId}/Images/Chapter/{imageIndex}`
- `ChapterRepository.Map` は `ImagePath` があるとき `ImageTag = IImageProcessor.GetImageCacheTag(baseItemPath, ImageDateModified)` を付与
- 画像ファイルを上書きしたら `ImageDateModified` を更新して `SaveChapters` しないと、クライアントが古いキャッシュを使い続ける

---

## 4. プラグインから利用できる API

存在をソースで確認したものだけを列挙する。

| API | 用途 | 確認箇所 |
|---|---|---|
| `BasePlugin<TConfiguration>` | プラグイン本体・設定保存 | 公式テンプレート |
| `IHasWebPages` | 管理画面の設定ページ | `MediaBrowser.Model.Plugins` |
| `IPluginServiceRegistrator` | DI へのサービス追加 | `MediaBrowser.Controller.Plugins` |
| `IScheduledTask` | 定期タスク / 手動再生成 | `MediaBrowser.Model.Tasks` |
| `ILibraryPostScanTask` | ライブラリスキャン完了後の処理 | `MediaBrowser.Controller.Library` |
| `ILibraryManager.GetItemList` | 動画一覧 | 同上 |
| `ILibraryManager.ItemAdded` / `ItemUpdated` | スキャン外の追加・更新検知 | 同上 |
| `IChapterManager.GetChapters` / `GetChapter` / `SaveChapters` | チャプター読取と ImagePath 更新 | `MediaBrowser.Controller.Chapters` |
| `IPathManager.GetChapterImagePath` / `GetChapterImageFolderPath` | 標準と同じ保存先 | `MediaBrowser.Controller.IO` |
| `IMediaEncoder.ExtractVideoImage` / `EncoderPath` | Jellyfin 内蔵 FFmpeg での静止画抽出 | `MediaBrowser.Controller.MediaEncoding` |
| `IDirectoryService` | 既存画像一覧 | 標準 Refresh と同じ |
| ASP.NET Controller + `Policies.RequiresElevation` | 設定画面の再生成ボタン | 既存プラグインで実績あり。アセンブリスキャンで登録 |

`IChapterManager` はプラグインから **呼び出して利用できる**。標準の画像抽出処理を差し替える公式フックは **存在しない**。

`IPluginServiceRegistrator` はプラグイン独自サービスの登録用。`IChapterManager` の再登録や Decorator による置換は、一部の第三者プラグインが行っているが、Jellyfin 公式の拡張ポイントとしては文書化されていない。

設定ページの旧インターフェース `IPluginConfigurationPage` は削除済み。現行は `IHasWebPages`。

---

## 5. 標準処理との競合可能性

競合の核心は `ChapterManager` のこの判定。

> 期待パスにファイルが既にあれば、標準処理は再抽出しない。

したがって次が成り立つ。

| 状況 | 標準処理の動き | プラグインへの影響 |
|---|---|---|
| 新規動画、画像なし | 開始時刻（先頭は 15 秒）で抽出 | その後プラグインが同じファイルをオフセット画像で上書きすれば、再生画面はオフセット画像を表示する |
| 再スキャン、ファイルあり | 再抽出しない | オフセット画像は維持される |
| 動画ファイルの更新で `DateModified` が変わる | 新しいファイル名で開始時刻画像を抽出 | プラグインが再度上書きする必要がある |
| 標準タスクとプラグインが同時に同じ動画を処理 | 一時的に開始時刻画像が残る、または上書き合戦 | 動画単位の排他が必要 |
| プラグインが独自ファイル名で保存 | 標準は別ファイルを作り、再生は標準画像を参照 | 採用不可 |

標準処理を止めずに共存するなら、

1. 標準が先に開始時刻画像を作ることを許容する
2. プラグインが **同じパス** へオフセット画像を安全に上書きする
3. `ImageDateModified` を更新する
4. 開始時刻・名称・終了相当のチャプター時刻は変更しない

という後処理方式になる。

`IChapterManager` を DI で差し替えれば標準抽出そのものを置き換えられるが、これは未サポート手法であり、仕様書の禁止方針に抵触する。本調査では採用しない。

---

## 6. 採用する実装方式

**方式名:** 標準互換の後処理上書き（Post-extraction overwrite）

標準 `ChapterManager` はそのまま動かす。プラグインは公式 API だけを使い、同じ保存規則で画像を差し替える。

### 6-1. 処理手順（1 動画）

1. プラグインが無効なら何もしない
2. `IChapterManager.GetChapters` でチャプターを読む（開始時刻は変更しない）
3. 各チャプターについて取得時刻を ticks で計算する  
   `captureTicks = StartPositionTicks + (offsetSeconds * TimeSpan.TicksPerSecond)`
4. 境界条件を適用する（後述）
5. `IMediaEncoder.ExtractVideoImage` で一時ファイルへ抽出
6. 成功したときだけ、標準パスへ原子的に置き換える（一時ファイル → 置換）
7. 失敗時は既存画像を残す
8. `ImagePath` は標準パス、`ImageDateModified` は新しい更新時刻にする
9. `StartPositionTicks` と `Name` はそのまま `SaveChapters` する
10. ログに開始位置・取得位置・FFmpeg 結果・保存結果を出す

`SaveChapters` は ImagePath / ImageDateModified の永続化に必要。仕様の「チャプター情報を変更しない」は、開始位置・名称・時間情報を指す。画像メタデータだけを更新する。

### 6-2. オフセット 0 秒

標準動作と一致させる。

- 先頭チャプターかつ開始 0 のとき: 標準と同じく `min(15秒, 再生時間)`
- それ以外: 開始時刻そのもの

オフセットが 1 秒以上のときは、仕様どおり `開始時刻 + オフセット` を使う。先頭チャプターの 15 秒補正はオフセット 0 のときだけ適用する。

### 6-3. 境界条件

仕様どおり、次を実装する。

- 取得時刻が **次チャプター開始時刻以上** なら、そのチャプターの画像は抽出しない
- 最終チャプターは動画終了時刻を上限にする
- 残り時間がオフセットより短い場合も、終了時刻を超えないようクランプする
- チャプターなしは何もしない
- FFmpeg 失敗はその動画の当該チャプターを失敗として記録し、既存画像を保持する
- 抽出をスキップしたチャプターは、標準が既に作った開始時刻画像を残す

### 6-4. 起動タイミング

標準抽出の直後を完全にはフックできないため、複数の公式入口で後処理する。

1. **`ILibraryPostScanTask`**  
   スキャン中抽出がオンのライブラリ向け。スキャン完了後に全対象動画を順次処理
2. **プラグイン独自 `IScheduledTask`**  
   標準の `RefreshChapterImages` タスク（毎日 02:00）の後に走らせる。既定は 03:00 など。設定画面の「既存画像を再生成」からも `ITaskManager` 経由で起動
3. **`ILibraryManager.ItemAdded` / `ItemUpdated`**  
   リアルタイム監視で追加された動画向け。ライブラリ全体スキャンを待たない
4. **設定画面の再生成**  
   管理者 API で上記タスクをキューする

いずれも 1 本ずつ処理し、同一動画の多重実行をロックで防ぐ。

### 6-5. 再生成時の既存ファイル

標準は「ファイルがあるから再抽出しない」。オフセット変更後の再生成では、プラグインが既存ファイルを無視して抽出し直し、成功時だけ置換する。一括削除はしない。

### 6-6. プラグイン無効化・アンインストール

- 動画ファイルとチャプター開始時刻は触らない
- 既に上書きした JPEG はメタデータフォルダに残る
- 標準に戻すには、対象の `chapters` フォルダの画像を消して標準タスクを再実行する、という運用を README に書く
- アンインストール処理で画像を消す必要はない（破損防止を優先）

---

## 7. 実装上の制限

1. **標準抽出を公式には止められない。** 新規抽出の直後、短時間だけ開始時刻画像が見えることがある。
2. **オフセット変更だけでは既存画像は変わらない。** 再生成タスクが必要。
3. **`DateModified` が変わるとファイル名が変わる。** 更新イベント後に再処理が必要。
4. **先頭チャプター 15 秒補正** は標準互換のためオフセット 0 にだけ入れる。仕様の表（00:00 → 00:10）とは、オフセット 0 のときだけ差が出る。
5. **ライブラリでチャプター画像抽出がオフ** なら、プラグインも抽出しない。
6. **平均チャプター間隔 1 秒未満** は標準が抽出をスキップする。プラグインも同じ条件でスキップする。
7. **ダミーチャプター** も `ChapterInfo` として保存される。対象に含める。
8. **10.11.x ではこの DLL は動かない。**
9. **この開発マシンには .NET SDK も Docker も Jellyfin もない。** Phase 2 のビルド前に .NET 10 SDK が必要。実機検証は TrueNAS 上の 12.4 で行う。
10. 実機は TrueNAS SCALE 上の Jellyfin 12.4 で確定。

---

## 8. 仕様との差分・確認事項

2026-12-19 時点の確定事項。

1. 実機 Jellyfin は TrueNAS SCALE 上の **12.4**
2. 取得時刻が次チャプターに達してスキップしたとき、標準が作った開始時刻画像を **残す**
3. オフセット 0 のとき、先頭チャプターは標準どおり **15 秒** にする
4. `IChapterManager` の DI 差し替えは **採用しない**

---

## 9. Phase 2 の作業内容（方式確定後）

- `net10.0` / ABI `12.0.0.0` のプラグインプロジェクト作成
- `Plugin` / `PluginConfiguration` / `IHasWebPages` 設定ページ
- 設定保存（オフセット 0–120、初期値 10、有効/無効）
- 起動ログ
- この段階では画像抽出エンジンはまだ入れない
- ビルド成功を確認してから Phase 3 へ進む

ビルドに必要なもの: .NET 10 SDK。現状この Mac には未インストール。
