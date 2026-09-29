<#
.SYNOPSIS
    アプリを実際に起動し、画面操作だけで一連の流れを通して検証・撮影します。

.DESCRIPTION
    1. ① 最新仕様の取込 で［最新仕様をダウンロードして構築］を押す（本物の Microsoft Learn から取得）
    2. 完了のメッセージを撮影して閉じる
    3. ② 機能群から選ぶ で Power Apps キャンバス アプリ・クラウド フロー・SharePoint リストを選んで作成
    4. ③ シナリオから選ぶ で「経費精算の申請・承認」を選び、希望を 1 つ変えて作成
    5. ④ 構築手順書 と ⑤ 最新仕様を調べる を撮影
    UI オートメーションで操作し、PrintWindow でウィンドウだけを取り込みます（手前の別窓が写らない）。

.PARAMETER SkipDownload
    最新仕様の取込を飛ばす（取込済みの DB で画面だけ撮るとき）。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\ui-e2e.ps1
#>
[CmdletBinding()]
param(
    [switch]$SkipDownload,
    [int]$DownloadTimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$outputDirectory = Join-Path $repositoryRoot 'build\screenshots'
$exe = Join-Path $repositoryRoot 'src\PpNavi.App\bin\Debug\net10.0-windows\PpNavi.App.exe'

& dotnet build (Join-Path $repositoryRoot 'src\PpNavi.App\PpNavi.App.csproj') --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'ビルドに失敗しました。' }

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -Namespace Win -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool PrintWindow(System.IntPtr hwnd, System.IntPtr hdcBlt, uint nFlags);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool GetWindowRect(System.IntPtr hWnd, out RECT lpRect);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool SetForegroundWindow(System.IntPtr hWnd);
[System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
public static extern System.IntPtr FindWindow(string lpClassName, string lpWindowName);
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern bool PostMessage(System.IntPtr hWnd, uint msg, System.IntPtr wParam, System.IntPtr lParam);
public struct RECT { public int Left, Top, Right, Bottom; }
'@

New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
$AE = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]

function Save-Window([IntPtr]$handle, [string]$name) {
    $rect = New-Object Win.Native+RECT
    [Win.Native]::GetWindowRect($handle, [ref]$rect) | Out-Null
    $bitmap = New-Object System.Drawing.Bitmap(($rect.Right - $rect.Left), ($rect.Bottom - $rect.Top))
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    [Win.Native]::PrintWindow($handle, $hdc, 2) | Out-Null
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()
    $path = Join-Path $outputDirectory $name
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    Write-Host "  撮影: $name"
}

function Find-ByName($root, [string]$name, $controlType = $null) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)
    if ($controlType) {
        $typeCondition = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $controlType)
        $condition = New-Object System.Windows.Automation.AndCondition($condition, $typeCondition)
    }
    return $root.FindFirst($Scope::Descendants, $condition)
}

function Wait-Element($root, [string]$name, $controlType = $null, [int]$seconds = 20) {
    $deadline = [DateTime]::Now.AddSeconds($seconds)
    while ([DateTime]::Now -lt $deadline) {
        $element = Find-ByName $root $name $controlType
        if ($element) { return $element }
        Start-Sleep -Milliseconds 300
    }
    throw "画面上に「$name」が見つかりません。"
}

function Select-Tab($root, [string]$name) {
    $tab = Wait-Element $root $name ([System.Windows.Automation.ControlType]::TabItem)
    $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1500
}

function Invoke-Button($root, [string]$name) {
    $button = Wait-Element $root $name ([System.Windows.Automation.ControlType]::Button)
    if (-not $button.Current.IsEnabled) { throw "ボタン「$name」が押せない状態です。" }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

# メッセージ ボックス（#32770）を待ち、撮影してから OK で閉じる
function Close-MessageBox([string]$title, [string]$shotName, [int]$seconds) {
    $deadline = [DateTime]::Now.AddSeconds($seconds)
    while ([DateTime]::Now -lt $deadline) {
        $handle = [Win.Native]::FindWindow('#32770', $title)
        if ($handle -ne [IntPtr]::Zero) {
            Start-Sleep -Milliseconds 800
            if ($shotName) { Save-Window $handle $shotName }
            $box = $AE::FromHandle($handle)
            $text = ($box.FindAll($Scope::Descendants, [System.Windows.Automation.Condition]::TrueCondition) |
                ForEach-Object { $_.Current.Name } | Where-Object { $_ -and $_.Length -gt 10 }) -join ' / '
            # OK ボタンを UI オートメーションで押す（WM_COMMAND IDOK の PostMessage では閉じなかった）
            $ok = $box.FindFirst($Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
            if ($ok) {
                $ok.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            }
            else {
                [Win.Native]::PostMessage($handle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null   # WM_CLOSE
            }

            $closeDeadline = [DateTime]::Now.AddSeconds(10)
            while ([Win.Native]::FindWindow('#32770', $title) -ne [IntPtr]::Zero -and [DateTime]::Now -lt $closeDeadline) {
                Start-Sleep -Milliseconds 200
            }
            if ([Win.Native]::FindWindow('#32770', $title) -ne [IntPtr]::Zero) { throw "メッセージ「$title」を閉じられません。" }
            Start-Sleep -Milliseconds 800
            return $text
        }
        Start-Sleep -Milliseconds 500
    }
    throw "メッセージ「$title」が $seconds 秒以内に出ませんでした。"
}

$process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -PassThru
try {
    $deadline = [DateTime]::Now.AddSeconds(40)
    while ($process.MainWindowHandle -eq [IntPtr]::Zero -and [DateTime]::Now -lt $deadline) {
        Start-Sleep -Milliseconds 300
        $process.Refresh()
    }
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw 'メインウィンドウが表示されませんでした。' }
    $handle = $process.MainWindowHandle
    Start-Sleep -Seconds 3
    [Win.Native]::SetForegroundWindow($handle) | Out-Null
    $root = $AE::FromHandle($handle)

    # ---- ① 最新仕様の取込 ----------------------------------------------
    Select-Tab $root '① 最新仕様の取込'
    Save-Window $handle '01a_最新仕様の取込_取込前.png'
    if (-not $SkipDownload) {
        $started = [DateTime]::Now
        Invoke-Button $root '最新仕様をダウンロードして構築'
        Start-Sleep -Seconds 12
        Save-Window $handle '01b_最新仕様の取込_実行中.png'
        $message = Close-MessageBox '最新仕様の取込' '01c_最新仕様の取込_完了メッセージ.png' $DownloadTimeoutSeconds
        Write-Host ("  取込にかかった時間: {0:N0} 秒" -f ([DateTime]::Now - $started).TotalSeconds)
        Write-Host "  完了メッセージ: $message"
        # メッセージを閉じると画面が再読込され、ボタンが再び押せる状態に戻る
        $button = Wait-Element $root '最新仕様をダウンロードして構築' ([System.Windows.Automation.ControlType]::Button)
        $deadline = [DateTime]::Now.AddSeconds(20)
        while (-not $button.Current.IsEnabled -and [DateTime]::Now -lt $deadline) { Start-Sleep -Milliseconds 300 }
        if (-not $button.Current.IsEnabled) { throw '取込後にボタンが押せる状態に戻りません。' }
        Start-Sleep -Seconds 2
    }
    Save-Window $handle '01d_最新仕様の取込_取込後.png'

    # ---- ② 機能群から選ぶ ----------------------------------------------
    Select-Tab $root '② 機能群から選ぶ'
    Save-Window $handle '02a_機能群から選ぶ_初期.png'
    foreach ($name in @('キャンバス アプリ', 'クラウド フロー（自動化・承認）')) {
        $item = Wait-Element $root $name ([System.Windows.Automation.ControlType]::TreeItem)
        $item.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds 400
    }
    $notify = Wait-Element $root '通知・承認の受け取り方' ([System.Windows.Automation.ControlType]::ComboBox)
    $notify.SetFocus()
    $notify.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    $teams = Wait-Element $notify 'Microsoft Teams' ([System.Windows.Automation.ControlType]::ListItem)
    $teams.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $notify.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Start-Sleep -Milliseconds 800
    Save-Window $handle '02b_機能群から選ぶ_選択後.png'
    Invoke-Button $root '構築手順を作成'
    Start-Sleep -Seconds 4
    Save-Window $handle '04a_構築手順書_機能群から作成.png'

    # ---- ③ シナリオから選ぶ ---------------------------------------------
    Select-Tab $root '③ シナリオから選ぶ'
    $scenario = Wait-Element $root '請求書の読み取りと転記の自動化' ([System.Windows.Automation.ControlType]::ListItem)
    $scenario.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1000
    Save-Window $handle '03a_シナリオから選ぶ_請求書.png'
    $scenario = Wait-Element $root '経費精算の申請・承認' ([System.Windows.Automation.ControlType]::ListItem)
    $scenario.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1000
    $scale = Wait-Element $root '利用規模' ([System.Windows.Automation.ControlType]::ComboBox)
    $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    $large = Wait-Element $scale '大規模（300 名超・10 万件超）' ([System.Windows.Automation.ControlType]::ListItem)
    $large.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $scale.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Start-Sleep -Milliseconds 800
    Save-Window $handle '03b_シナリオから選ぶ_経費精算_規模変更.png'
    Invoke-Button $root 'このシナリオで構築手順を作成'
    Start-Sleep -Seconds 4
    Save-Window $handle '04b_構築手順書_シナリオから作成.png'

    # ---- ⑤ 最新仕様を調べる ---------------------------------------------
    Select-Tab $root '⑤ 最新仕様を調べる'
    $keyword = Wait-Element $root 'キーワード' ([System.Windows.Automation.ControlType]::Edit)
    $keyword.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('承認')
    Invoke-Button $root '検索'
    Start-Sleep -Seconds 2
    Save-Window $handle '05a_最新仕様を調べる_公式ドキュメント.png'
    Select-Tab $root 'リリース計画（新機能）'
    $keyword.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
    Invoke-Button $root '検索'
    Start-Sleep -Seconds 2
    Save-Window $handle '05b_最新仕様を調べる_リリース計画.png'

    # ---- ⑥ シナリオ候補（公開情報） -----------------------------------
    Select-Tab $root '⑥ シナリオ候補（公開情報）'
    Save-Window $handle '06a_シナリオ候補_初期.png'
    Invoke-Button $root '公開シナリオ集から集める'
    $message = Close-MessageBox '公開シナリオ集' '06b_シナリオ候補_公開シナリオ集の結果.png' 180
    Write-Host "  公開シナリオ集: $message"
    $keyword = Wait-Element $root '検索キーワード' ([System.Windows.Automation.ControlType]::Edit)
    $keyword.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('承認 ワークフロー')
    Invoke-Button $root 'Microsoft Learn を検索'
    $message = Close-MessageBox 'Microsoft Learn 検索' $null 120
    Write-Host "  キーワード検索: $message"
    $filter = Wait-Element $root '候補を絞り込む' ([System.Windows.Automation.ControlType]::Edit)
    $filter.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('')
    Start-Sleep -Milliseconds 1500
    Save-Window $handle '06c_シナリオ候補_一覧.png'

    # 候補を 1 件に絞って選び、必要なら追加する（既に追加済みならボタンは押せない）
    $filter.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('ベンダーの請求書')
    Start-Sleep -Milliseconds 1500
    $status = Wait-Element $root '表示する候補' ([System.Windows.Automation.ControlType]::ComboBox)
    $status.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 400
    (Wait-Element $status 'すべて' ([System.Windows.Automation.ControlType]::ListItem)).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $status.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Start-Sleep -Milliseconds 1500
    Save-Window $handle '06d_シナリオ候補_選択.png'
    $add = Wait-Element $root 'シナリオとして追加' ([System.Windows.Automation.ControlType]::Button)
    if ($add.Current.IsEnabled) {
        $add.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        $message = Close-MessageBox 'シナリオの追加' '06e_シナリオ候補_追加完了.png' 30
        Write-Host "  追加: $message"
    }
    else {
        Write-Host '  追加: すでに追加済みのため省略'
    }

    # ③ で追加したシナリオを選び、手順書を作る（出典が手順書に載る）
    Select-Tab $root '③ シナリオから選ぶ'
    $custom = $null
    $deadline = [DateTime]::Now.AddSeconds(10)
    while (-not $custom -and [DateTime]::Now -lt $deadline) {
        $items = $root.FindAll($Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)))
        $custom = $items | Where-Object { $_.Current.Name -like '*（追加）' } | Select-Object -First 1
        if (-not $custom) { Start-Sleep -Milliseconds 400 }
    }
    if (-not $custom) { throw '③ に追加したシナリオが見つかりません。' }
    $custom.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView()
    $custom.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1200
    Save-Window $handle '03c_シナリオから選ぶ_追加したシナリオ.png'
    Invoke-Button $root 'このシナリオで構築手順を作成'
    Start-Sleep -Seconds 4
    Save-Window $handle '04c_構築手順書_追加したシナリオから作成.png'

    # ---- ⑦ 手順の内容更新 -----------------------------------------------
    Select-Tab $root '⑦ 手順の内容更新'
    Start-Sleep -Seconds 3
    Invoke-Button $root 'MS Learn から最新を取得して差分を確認'
    $message = Close-MessageBox '手順の内容更新' '07a_手順の内容更新_取得結果.png' 300
    Write-Host "  手順の内容更新: $message"

    Start-Sleep -Seconds 2
    Save-Window $handle '07b_手順の内容更新_公式が更新された手順.png'

    # 要確認の手順があれば、選ばれている 1 件に公式の最新手順を追記してみる。
    # 検証で入れた更新は最後に取り消して「要確認」に戻す（実際に反映するかは利用者が決める）
    $before = "$(& sqlcmd -S '.\SQLEXPRESS' -E -d PpBuildNaviDb -h -1 -W -Q 'SET NOCOUNT ON; SELECT ISNULL(MAX(update_id), 0) FROM dbo.t_step_update;' | Select-Object -First 1)".Trim()
    $apply = Wait-Element $root 'この内容で更新' ([System.Windows.Automation.ControlType]::Button)
    if (-not $apply.Current.IsEnabled) { throw '要確認の手順が無いため、更新の操作を確かめられません。' }
    $apply.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 4
    $filter = Wait-Element $root '表示する手順' ([System.Windows.Automation.ControlType]::ComboBox)
    $filter.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 400
    (Wait-Element $filter '本文を更新した手順' ([System.Windows.Automation.ControlType]::ListItem)).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $filter.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
    Start-Sleep -Seconds 2
    Save-Window $handle '07c_手順の内容更新_更新後.png'

    # 更新した本文が手順書に反映されることを確認する
    Select-Tab $root '② 機能群から選ぶ'
    Invoke-Button $root '構築手順を作成'
    Start-Sleep -Seconds 4
    Save-Window $handle '04d_構築手順書_更新した手順を含む.png'
    & sqlcmd -S '.\SQLEXPRESS' -E -d PpBuildNaviDb -Q "SET NOCOUNT ON; UPDATE dbo.t_step_review SET baseline_hash = 'UNREVIEWED' WHERE step_key IN (SELECT step_key FROM dbo.t_step_update WHERE update_id > $before); DELETE FROM dbo.t_step_update WHERE update_id > $before;" | Out-Null
    Write-Host '  手順の内容更新: 検証で入れた更新を取り消し、要確認に戻しました'

    # 取込の履歴（2 回目以降は「新規」「更新」の件数で前回との差が分かる）
    Select-Tab $root '① 最新仕様の取込'
    Save-Window $handle '01e_最新仕様の取込_履歴.png'
}
finally {
    if (-not $process.HasExited) {
        $process.CloseMainWindow() | Out-Null
        Start-Sleep -Milliseconds 1000
        if (-not $process.HasExited) { $process.Kill() }
    }
}

Write-Host ''
Write-Host "スクリーンショット: $outputDirectory" -ForegroundColor Green
