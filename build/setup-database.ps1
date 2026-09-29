<#
.SYNOPSIS
    PpBuildNaviDb（Power Platform 構築手順ナビのデータベース）を作成します。

.DESCRIPTION
    db\01_schema.sql を sqlcmd で実行します。「無い物だけ作る」書き方なので何度実行しても安全です。
    マスタ（機能群・希望・手順テンプレート・シナリオ）は seed フォルダーのテキストが正で、
    アプリの起動時に自動で DB へ同期されます（ここでは入れません）。
    最新仕様（公式ドキュメント・リリース計画）はアプリの ① 画面のボタンで取得します。

    ファイルは BOM 無し UTF-8 なので、必ず -f 65001 を付けて実行します（省くと日本語が化けて構文エラーになる）。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\setup-database.ps1
#>
[CmdletBinding()]
param(
    [string]$Server = '.\SQLEXPRESS'
)

$ErrorActionPreference = 'Stop'

# param の既定値では $PSScriptRoot が入らない環境があるため、本文で決める
$repositoryRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$script = Join-Path $repositoryRoot 'db\01_schema.sql'

if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    throw 'sqlcmd が見つかりません。SQL Server Command Line Utilities（または SSMS）を入れてください。'
}

Write-Host "接続先: $Server"
& sqlcmd -S $Server -E -f 65001 -b -i $script
if ($LASTEXITCODE -ne 0) {
    throw "スキーマの作成に失敗しました（終了コード $LASTEXITCODE）。"
}

Write-Host ''
Write-Host '作成された表:'
& sqlcmd -S $Server -d PpBuildNaviDb -E -f 65001 -h -1 -W -Q "SET NOCOUNT ON; SELECT name FROM sys.tables ORDER BY name;"

Write-Host ''
Write-Host '完了しました。アプリを起動すると手順テンプレートが同期されます。' -ForegroundColor Green
Write-Host '起動後、① 最新仕様の取込 で［最新仕様をダウンロードして構築］を押してください。'
