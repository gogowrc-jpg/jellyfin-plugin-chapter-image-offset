# チャプター画像オフセット

![GitHub all releases](https://img.shields.io/github/downloads/gogowrc-jpg/jellyfin-plugin-chapter-image-offset/total)

Jellyfin 12.4 向けプラグインです。チャプターの開始時刻そのものではなく、指定した秒数後のフレームをチャプター画像として保存します。

チャプターの開始位置・名称・動画ファイル・ポスター・背景は変更しません。

English documentation: [README.md](README.md)

## 対象環境

- Jellyfin Server 12.4
- .NET 10
- ABI: `12.0.0.0`

Jellyfin 10.11.x では動作しません。

## 動作の概要

1. Jellyfin 標準のチャプター画像抽出はそのまま動きます。先頭以外のチャプターは開始時刻そのもので取得するため、暗転やフェードインの直後だと画像が黒くなりやすいです。
2. このプラグインが、同じ保存場所・同じファイル名へ、オフセット後の画像を上書きします。
3. 再生画面は Jellyfin 標準のチャプター画像 API を使うため、追加のクライアント設定は不要です。

取得時刻:

```
取得時刻 = チャプター開始時刻 + オフセット秒数
```

例外:

- オフセット 0 秒: Jellyfin 標準と同じです。先頭チャプターが 0 秒開始のときだけ 15 秒地点を使います。
- 取得時刻が次チャプター開始以上: そのチャプターは抽出せず、既存画像を残します。
- 最終チャプター: 動画終了時刻を上限にします。

## リポジトリからインストール

1. Jellyfin の **ダッシュボード → プラグイン → リポジトリ** を開きます。
2. 次の URL を追加します。

```text
https://raw.githubusercontent.com/gogowrc-jpg/jellyfin-plugin-chapter-image-offset/main/manifest.json
```

3. **カタログ** から **チャプター画像オフセット**（Chapter Image Offset）をインストールし、Jellyfin を再起動します。

## 手動インストール

1. [Releases](https://github.com/gogowrc-jpg/jellyfin-plugin-chapter-image-offset/releases) から `ChapterImageOffset_1.0.8.0.zip` を取得します。
2. Jellyfin を停止します。
3. プラグインディレクトリへ展開し、`Jellyfin.Plugin.ChapterOffset.dll` と `meta.json` が入ったフォルダを置きます。
4. Jellyfin を起動します。

公式 Docker イメージのプラグインディレクトリは `/config/plugins` です。LinuxServer イメージでは `/config/data/plugins` です。

TrueNAS SCALE の ixVolume を使う場合の例:

```text
/mnt/.ix-apps/app_mounts/jellyfin/config/plugins/ChapterImageOffset_1.0.8.0/
```

フォルダとファイルの所有者は、Jellyfin コンテナの実行ユーザーに合わせます。TrueNAS Community アプリの既定は UID/GID `568` です。

## 設定方法

1. ダッシュボード → プラグイン → チャプター画像オフセット（Chapter Image Offset）を開きます。
2. **オフセット秒数** を 0〜120 で指定します。欄には現在保存されている秒数が表示されます。プラグインが無効でも表示・変更できます。初回起動時の値は 10 です。
3. **保存** を押します。保存できると **保存しました** と表示されます。
4. その下の **有効にする** トグルを切り替えます。この操作はすぐに保存されます。

設定画面は Jellyfin の表示言語に従います。表示言語が日本語のときは日本語、それ以外は英語です。

トグルがオフのとき、このプラグインは画像の作成も上書きもしません。保存済みのオフセット秒数は表示したまま変更できます。Jellyfin 標準のチャプター画像作成はそのまま動きます。スケジュールタスクは一覧に残りますが、無効中はすぐに終了します。

設定は `plugins/configurations/` 配下に保存され、サーバー再起動後も保持されます。

ライブラリ側で **チャプター画像の抽出** が有効になっている必要があります。

## 既存画像の再生成

オフセットを変えただけでは、既存の画像ファイルは自動では作り直されません。ダッシュボード → スケジュールされたタスク → **Regenerate Chapter Offset Images** を実行します。

再生成は動画を 1 本ずつ処理します。途中の動画が失敗しても、残りの動画の処理は続きます。失敗した画像は既存ファイルを残します。

新規追加やライブラリスキャン後は、次の経路でオフセットが適用されます。

- ライブラリスキャン完了後の post-scan 処理
- 毎日 03:00 の **Apply Chapter Image Offset** タスク
- ライブラリ監視による追加・更新の検知

標準の **Extract Chapter Images** タスクは毎日 02:00 です。

**Apply Chapter Image Offset** は、同じオフセットで処理済みの動画をスキップします。純正抽出より先に実行しても、画像ファイルが無ければこのプラグインが作成します。

## ビルド

このリポジトリでは .NET 10 SDK が必要です。

```bash
dotnet build Jellyfin.Plugin.ChapterOffset.sln -c Release
./scripts/package.sh
```

生成物:

- `dist/ChapterImageOffset_1.0.8.0/Jellyfin.Plugin.ChapterOffset.dll`
- `dist/ChapterImageOffset_1.0.8.0/meta.json`
- `dist/ChapterImageOffset_1.0.8.0.zip`

## アンインストール

1. Jellyfin を停止します。
2. `plugins/ChapterImageOffset_1.0.8.0/` を削除します。
3. 必要なら `plugins/configurations/Jellyfin.Plugin.ChapterOffset.xml` を削除します。
4. Jellyfin を起動します。

プラグインを外しても、動画ファイルとチャプター時刻は残ります。すでに上書きしたチャプター画像 JPEG はメタデータフォルダに残ります。標準の開始時刻画像へ戻す場合は、対象アイテムの metadata 内 `chapters` フォルダの画像を削除し、標準の **Extract Chapter Images** タスクを実行してください。

## ログ

サーバーログに `[ChapterOffset]` 付きで出力します。

## 制限

- 標準抽出を公式には止められないため、新規抽出の直後に短いあいだ開始時刻の画像が見えることがあります。
- 取得時刻が次チャプターに達してスキップした場合、標準が作った開始時刻画像を残します。

## 寄付

このプラグインが気に入ったら、PayPal でサポートできます。

https://paypal.me/gogowrc

## ライセンス

MIT License です。詳細は [LICENSE](LICENSE) を見てください。

利用・改変・再配布はできます。派生を公開する場合は、元のプロジェクトが分かるように著作権表示とライセンス文を残してください。
