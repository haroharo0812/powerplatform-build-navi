# Power Platform 構築手順ナビ

Power Platform（Power Apps / Power Automate / Dynamics 365 / SharePoint リスト ほか）の**最新の公式仕様をダウンロードして内部（SQL Server）に構築**し、
**希望に応じた構築手順書**を作る Windows アプリです。C# / .NET 10 / Windows フォーム / SQL Server 2022 Express。

- 最新仕様の取得は**ボタンを押したときだけ**行います（通常 1〜2 分かかるため、自動実行はしません）
- 手順書の作り方は 2 通り
  - **機能群から選ぶ**: Power Apps・Power Automate・Dynamics 365・SharePoint リストなど 15 の機能群から選ぶ
  - **シナリオから選ぶ**: 「経費精算の申請・承認」などの業務効率化例ほか 16 シナリオから選ぶ
- どちらも「希望」（保存先・利用者・端末・環境・ライセンス・通知・規模・AI・オンプレミス接続）で手順が変わります
- **シナリオは公開情報から候補を探して、必要なものだけ任意で追加**できます（⑥）。候補・追加したシナリオ・手順書のすべてに**出典 URL** を記録します

## 画面

| タブ | できること |
|---|---|
| ① 最新仕様の取込 | ［最新仕様をダウンロードして構築］で Microsoft Learn の目次・手順ページ・リリース計画・Learn モジュールを取得。取得元ごとの件数、取込の履歴とログ、前回からの差分（新規・削除・更新）を表示 |
| ② 機能群から選ぶ | 製品ごとの木で機能群にチェック → 希望を選ぶ → ［構築手順を作成］。作る前に章数・手順数・時間・自動で加わる機能群を表示 |
| ③ シナリオから選ぶ | シナリオを選ぶと機能群と希望の初期値が入る（橙色）。希望は変更可。シナリオ固有の手順（リストの列設計・承認経路など）も入る |
| ④ 構築手順書 | 作った手順書の一覧・表示。HTML / Markdown / テキストで保存、既定のブラウザーで開く |
| ⑤ 最新仕様を調べる | 取り込んだ公式ドキュメントの目次（手順ページは見出し・公式手順つき）とリリース計画を検索 |
| ⑥ シナリオ候補（公開情報） | ［公開シナリオ集から集める］［Microsoft Learn を検索］［URL を候補に加える］で候補を集め、選んだ候補だけを編集して［シナリオとして追加］。候補は「未追加 / 追加済み / 除外」で管理 |

画面の実物は `build/screenshots/`、生成した手順書の実物は `samples/` にあります。

## 手順書の中身

- 章立て: **事前準備 → 機能群ごとの構築・設定 → テストと展開 → 運用と保守**、付録に最新仕様トピック（リリース計画）・学習リソース・参照した公式ドキュメント一覧
- 各手順: 操作・確認ポイント・作業時間の目安・**公式ドキュメントへのリンク（最終更新日付き）**・**公式手順の抜粋**
- 最新仕様との照合: 参照先の公式ページが**最新の目次から消えていれば「仕様変更」**、**前回の取込以降に更新されていれば「更新」**として冒頭に注意を出す
- 注意ルール: 「M365 の範囲なのに Premium の要素を選んだ」「Excel で中規模以上」「社外利用なのにキャンバス アプリ」などを冒頭で指摘
- 自動追加: 希望や前提から必要な機能群を加える（保存先 Dataverse → Dataverse、モデル駆動型 → Dataverse、社外利用 → Power Pages、3 環境 → ALM）

## シナリオ候補（公開情報から任意で追加）

| 探し方 | 取得先 | 内容 |
|---|---|---|
| 公開シナリオ集から集める | Learn の目次 `power-platform/architecture`（参照アーキテクチャ・ソリューションのアイデア）、`power-platform/guidance`（実際のケース スタディ） | 74 件（2026-09-23 実測・約 5 秒）。各ページの説明・最終更新日・見出しも取得 |
| Microsoft Learn を検索 | `https://learn.microsoft.com/api/search?search=…&locale=ja-jp`（上位 50 件） | Power Platform と Dynamics 365（Sales / Customer Service / Field Service / Business Central）のページだけを残し、使っている機能群を推定できたものを最大 30 件 |
| URL を候補に加える | 利用者が見つけた任意の公開ページ | 題名・説明・更新日をページから取得 |

- 候補ごとに **出典 URL（重複しない）・取得元名・出典の最終更新日・見つけた日時・検索キーワード** を記録します。集め直しても、追加済み・除外の状態は保たれます。
- 候補には、本文から推定した機能群（seed の `keywords:`）と希望の初期値が入ります。追加する前に名前・分類・概要・機能群・希望を直せます。
- 追加したシナリオは seed とは別の表（`u_scenario`、コード U0001〜）に入るため、seed を更新しても消えません。③ に「（追加）」付きで並び、出典リンクと削除ボタンが出ます。
- 追加したシナリオで作った手順書には、概要に **出典** が載り、事前準備の最初に「参考にした公開事例（出典）を読み、自社の業務との違いを整理する」手順が入ります。
- 公開シナリオ集の取得元は `seed/10_features.txt` の `@casesource` で増やせます。

## 最新仕様の取得元（いずれも認証不要の公開情報）

| 内容 | URL | 件数（2026-09-23 実測） |
|---|---|---|
| 公式ドキュメントの目次 | `https://learn.microsoft.com/ja-jp/<場所>/toc.json`（19 か所） | 9,875 ページ |
| 手順ページの本文 | 手順テンプレートが参照する Learn ページ | 137 ページ（ms.date・見出し・番号付き手順を抽出） |
| リリース計画 | `https://releaseplans.microsoft.com/ja-JP/allreleaseplans/?page=N` | 1,253 件（日本での提供時期つき） |
| Learn モジュール | `https://learn.microsoft.com/api/catalog/?locale=ja-jp&type=modules&product=…` | 1,241 件 |

1 か所で失敗しても止めずに続け、「成功 / 一部失敗 / 失敗 / 中止」を記録します。リリース計画は全ページそろったときだけ反映します（途中までの取得で既存データを消さないため）。

## セットアップ

```powershell
# 1. データベースを作る（何度実行しても安全）
powershell -ExecutionPolicy Bypass -File build\setup-database.ps1

# 2. 発行してデスクトップにショートカットを作る
powershell -ExecutionPolicy Bypass -File build\create-shortcut.ps1
```

起動したら ① で［最新仕様をダウンロードして構築］を押します。接続先は `appsettings.json`（または環境変数 `PPNAVI_CONNECTION`）で変えられます。

## 構成

```
db/01_schema.sql          DB 定義（マスタ 10 表・最新仕様 7 表・シナリオ候補 2 表・手順書 1 表）
seed/*.txt                手順テンプレート（マスタの正）。起動時に内容が変わっていれば DB へ同期
src/PpNavi.Core           画面に依存しない処理
  Seed/                   seed の読み取りと整合性検査
  Spec/                   Learn 目次・ページ・リリース計画・カタログの取得と解析
  Generation/             条件式・手順書の組み立て（GuideBuilder）
  Export/                 HTML / Markdown / テキスト出力
  Repositories/ Services/ DB アクセスと取込処理（SpecUpdateService）
src/PpNavi.App            Windows フォーム（Designer を使わずコードで構築）
tests/PpNavi.Tests        xUnit（DB テストは PpBuildNaviDb_Test を自動作成）
build/                    DB 作成・ショートカット作成・画面操作の通し検証（ui-e2e.ps1）
```

## 手順テンプレートの追加・修正（seed の書き方）

`seed/*.txt` を編集して、アプリを再起動（またはメニュー［ツール］→［手順テンプレートを seed から読み直す］）すると反映されます。
誤り（存在しない機能群・質問・選択肢、書式違い、重複など）があれば同期せずにエラーを表示します。

```
@step CLOUD_FLOW.notify_teams        ← @step <機能群>.<キー>
phase: 3                             ← 1 事前準備 / 2 構築 / 3 設定・連携 / 4 テスト・展開 / 5 運用
sort: 21
title: Teams に通知する
when: notify=teams,both              ← 条件（; は AND、, は OR、!= は否定、feature=XXX で機能群の有無）
doc: power-automate/teams/send-a-message-in-teams   ← Learn のページキー（ja-jp/ 以降）
minutes: 20
body:
1. ［Microsoft Teams - …］を追加し、…
2. …
check: 投稿先にメッセージが表示されること。
```

そのほか `@feature`（機能群）、`@source`（目次の取得元）、`@question` / `@choice`（希望）、`@rule`（注意ルール）、`@scenario` / `@sstep`（シナリオとシナリオ固有手順）があります。書式は各ファイル冒頭のコメントを参照してください。

## テスト

```powershell
dotnet test tests\PpNavi.Tests                     # 211 件（通常はネットワークに出ない）
$env:PPNAVI_LIVE=1; dotnet test tests\PpNavi.Tests --filter LiveSpecTests     # 本物の Microsoft から取得して全参照ページの実在とシナリオ候補の収集・検索を検証
powershell -ExecutionPolicy Bypass -File build\ui-e2e.ps1                        # 画面操作だけで ①〜⑥ を通して撮影（-SkipDownload で①の取込を省略）
```

## 注意

- 画面の名称や配置は製品の更新で変わります。手順書の各手順にある公式ドキュメント（最終更新日付き）を併せて確認してください。
- ライセンスの記載は判断材料です。購入・契約の前に Microsoft またはパートナーの最新情報で確認してください。
- 公式手順の抜粋は Microsoft Learn の該当ページから取り出した要約で、社内での構築作業の参照用です。
