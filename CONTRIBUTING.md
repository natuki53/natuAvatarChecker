# 開発とコントリビューション

不具合の報告、誤検出の再現手順、ドキュメントの改善、コードの変更を歓迎します。[操作ガイド](docs/guide/index.md) と [変更履歴](CHANGELOG.md) もご覧ください。

## 不具合を報告する

GitHub Issues で同じ症状の報告があるか確認してください。新しい報告には、Unity、VRChat SDK、natuAvatarChecker のバージョンと、再現手順、期待した結果、実際の結果を記載します。

- 検査に関する報告では、検査対象が PC / Quest のどちらか、シーン上のアバターかプレハブかを記載してください。
- プレビューに関する報告では、編集モード / Play モード、NDMF と Gesture Manager の有無を記載してください。
- 画像やログを共有するときは、アカウント情報、認証情報、ローカルパスを取り除いてください。再現には、可能な範囲で最小構成のオブジェクトを使ってください。

## 開発環境を用意する

このリポジトリは Unity のローカルパッケージです。動作確認用の Unity プロジェクトは別に用意します。検証したバージョンは [操作ガイド](docs/guide/index.md#動作環境) に記載しています。

1. VRChat SDK - Avatars を導入したプロジェクトを用意します。
2. このリポジトリを Unity プロジェクトの外にクローンします。
3. **Window > Package Manager > + > Add package from disk…** でリポジトリ直下の `package.json` を選びます。
4. `Editor/` を編集して Unity に戻り、Console と **Tools > natuAvatarChecker** を確認します。

次のように配置する場合は、動作確認用プロジェクトの `Packages/manifest.json` にも相対パスで指定できます。相対パスの起点は `Packages/` です。

```text
workspace/
├── AvatarTest/
│   └── Packages/manifest.json
└── natuAvatarChecker/
    ├── package.json
    ├── Editor/
    └── Tests/
```

```json
{
  "dependencies": {
    "com.natuki.natuavatarchecker": "file:../../natuAvatarChecker"
  },
  "testables": [
    "com.natuki.natuavatarchecker"
  ]
}
```

既存の `dependencies` と `testables` には該当項目だけを追記します。`testables` は次のテストで使います。

## 変更を検証する

Unity Test Framework を導入し、**Window > General > Test Runner > EditMode** から `natuAvatarChecker.Editor.Tests` を実行します。EditMode テストにアバターの購入やダウンロードは不要です。

| 変更箇所 | 確認内容 |
| --- | --- |
| 検査ルール | 問題を検出する例と、正常な設定を誤検出しない例。数値判定ではしきい値の前後も確認します。 |
| 撮影ステージ | 該当する操作、Play 終了後のシーンと視点の復元。連携を変更した場合は単体と連携時の両方を確認します。 |
| UI | 日本語と英語、幅の狭いウィンドウでの表示と操作。 |
| 配布物 | ZIP を展開し、`package.json` から導入できることを確認します。 |

## プルリクエストを作成する

- 変更の目的に合わせて `fix/`、`feat/`、`docs/` などで始まるブランチを使います。
- Unity のアセットは対応する `.meta` と一緒に管理します。ファイルを移動するときは GUID を維持してください。
- 利用者に影響する変更は `CHANGELOG.md` にまとめます。外部素材を追加するときは、出典、ライセンス、加工内容を `THIRD_PARTY_NOTICES.md` に記載してください。
- 変更の目的、再現手順、確認した環境と結果、未確認の項目を記載してください。個人の設定、生成したレポートや ZIP、再配布できない素材は含めないでください。

## 操作ガイドを更新する

GitHub Pages は main の docs フォルダーから公開します。トップページは [docs/index.html](docs/index.html) と docs/assets/css/home.css、ガイド本文は [docs/guide/index.md](docs/guide/index.md)、共通の表示は docs/_layouts/default.html と docs/assets/css/guide.css、目次・検索と画像の拡大は docs/assets/js/guide.js で管理します。見出しを変えるときは既存のリンク先も確認してください。

ロゴとアイコンは docs/assets/brand、スクリーンショットは docs/assets/screenshots に配置します。配布 ZIP にはガイド本文と README 用の SVG 4 点を収録します。ガイド本文では画像のリンクに公開先の URL を指定し、Pages のレイアウトが表示時に相対パスに置き換えます。画像を更新したら、説明、代替テキスト、画像サイズも見直してください。

Docker と Python 3 がある環境では、リポジトリ直下の PowerShell から次の手順でプレビューできます。

```powershell
$web = [IO.Directory]::CreateTempSubdirectory('checker-site-').FullName
$site = New-Item -ItemType Directory -Path "$web/natuAvatarChecker"
docker run --rm -e GITHUB_WORKSPACE=/work -e INPUT_SOURCE=docs -e INPUT_DESTINATION=site -e GITHUB_REPOSITORY=natuki53/natuAvatarChecker -e GITHUB_API_URL=https://api.github.com --mount "type=bind,source=$PWD/docs,destination=/work/docs,readonly" --mount "type=bind,source=$site,destination=/work/site" ghcr.io/actions/jekyll-build-pages:latest
python -m http.server 5174 --bind 127.0.0.1 --directory $web
```

[トップページ](http://127.0.0.1:5174/natuAvatarChecker/) と [操作ガイド](http://127.0.0.1:5174/natuAvatarChecker/guide/) を開き、目次からの移動と画像の拡大を確認します。本文を編集したときは再ビルドしてください。

## 配布用 ZIP を確認する

リポジトリ直下で PowerShell 7 を使って実行します。

```powershell
pwsh -NoProfile -File .github/package.ps1
```

スクリプトは **現在のコミット（HEAD）** のパッケージ情報、Unity のメタデータ、GUID、アセンブリ定義を確認し、リポジトリ直下に `com.natuki.natuavatarchecker-<version>.zip` を生成して SHA-256 を表示します。未コミットの変更は含まれません。GitHub Actions の Package ワークフローはこの検証を実行します。Unity のテスト結果は別途プルリクエストに記載してください。

### メンテナー向けのリリース手順

1. `package.json` のバージョンと `CHANGELOG.md` の見出しをそろえます。例としてバージョン `0.1.0` の見出しは `## 0.1.0` です。
2. 配布予定のコミットから ZIP を生成し、動作確認用のプロジェクトで導入とテストを行います。
3. リリースを公開するときは、公開リポジトリ `natuki53/natuAvatarChecker` の Actions 変数 `VPM_RELEASE_ENABLED` を `true` に設定し、検証したコミットに対応する正式版タグ（例 `v0.1.0`）をプッシュします。
4. GitHub Releases の ZIP をダウンロードし、内容を検証します。Windows と Linux では改行コードにより ZIP のハッシュが異なる場合があります。[配布一覧](https://natuki53.github.io/vpm/index.json) の `zipSHA256` と照合する対象は公開された ZIP です。一覧の更新は [natuki53/vpm](https://github.com/natuki53/vpm) で管理します。
