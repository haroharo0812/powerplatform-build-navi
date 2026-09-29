<#
.SYNOPSIS
    Release で発行し、デスクトップに起動用ショートカットを作成します。

.DESCRIPTION
    src\PpNavi.App を build\publish に発行し（appsettings.json と seed フォルダーも一緒に出力される）、
    その実行ファイルを指すショートカット（.lnk）をデスクトップに置きます。
    作業フォルダーを発行先にしないと appsettings.json と seed を読めないため、必ず発行先を指定します。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\create-shortcut.ps1
#>
[CmdletBinding()]
param(
    [string]$Name = 'Power Platform 構築手順ナビ'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$project = Join-Path $repositoryRoot 'src\PpNavi.App\PpNavi.App.csproj'
$publish = Join-Path $repositoryRoot 'build\publish'

Write-Host "発行しています…（$publish）"
& dotnet publish $project -c Release -o $publish --nologo -v q
if ($LASTEXITCODE -ne 0) {
    throw "発行に失敗しました（終了コード $LASTEXITCODE）。"
}

$exe = Join-Path $publish 'PpNavi.App.exe'
if (-not (Test-Path $exe)) { throw "実行ファイルが見つかりません: $exe" }
if (-not (Test-Path (Join-Path $publish 'seed'))) { throw 'seed フォルダーが発行先にありません。' }

# OneDrive にリダイレクトされている場合もあるので、既知のフォルダーから求める
$desktop = [Environment]::GetFolderPath('Desktop')
$linkPath = Join-Path $desktop "$Name.lnk"

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($linkPath)
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $publish
$shortcut.IconLocation = "$exe,0"
$shortcut.Description = 'Power Platform の最新仕様を取り込み、希望に応じた構築手順書を作ります。'
$shortcut.WindowStyle = 1
$shortcut.Save()
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null

Write-Host ''
Write-Host 'ショートカットを作成しました。' -ForegroundColor Green
Write-Host "  場所        : $linkPath"
Write-Host "  起動する対象: $exe"
Write-Host ''
Write-Host 'データベースがまだの場合は、先に build\setup-database.ps1 を実行してください。'
