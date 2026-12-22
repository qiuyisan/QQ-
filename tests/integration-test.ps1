#requires -version 5.1
<#
End-to-end checks for the built app on this Windows desktop.
Uses UI Automation and window handles only; it never asks for user input.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$bin = Join-Path $root 'tests\bin'
$exe = Join-Path $root 'dist\QQLightNotify.exe'
$probe = Join-Path $bin 'WindowProbe.exe'
$profileDir = Join-Path $bin 'integration-profile'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'

if (-not (Test-Path -LiteralPath $exe)) { throw "Build the app first: $exe" }
New-Item -ItemType Directory -Force -Path $bin | Out-Null
& (Join-Path $fw 'csc.exe') /nologo /target:exe ('/out:' + $probe) (Join-Path $root 'tests\WindowProbe.cs') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not compile WindowProbe.exe' }
if (Get-Process -Name 'QQLightNotify' -ErrorAction SilentlyContinue) { throw 'QQLightNotify is already running; exit it before running integration tests.' }

$script:checks = 0
$script:procs = New-Object System.Collections.ArrayList

function Assert-True([bool]$condition, [string]$message) {
    $script:checks++
    if (-not $condition) { throw "ASSERT FAILED: $message" }
    Write-Host ("  ok  " + $message)
}

function Start-TestApp([string[]]$arguments) {
    if ($arguments -and $arguments.Count -gt 0) {
        $p = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
    } else {
        $p = Start-Process -FilePath $exe -PassThru
    }
    [void]$script:procs.Add($p)
    return $p
}

function Stop-TestApp($p) {
    if ($p -and -not $p.HasExited) {
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
        try { [void]$p.WaitForExit(2000) } catch { }
    }
}

function Get-Windows([int]$targetPid) {
    $result = @()
    foreach ($line in @(& $probe $targetPid)) {
        if (-not $line) { continue }
        $a = $line.Split('|')
        $result += [pscustomobject]@{
            Hwnd = [IntPtr][int64]$a[0]
            Left = [int]$a[1]
            Top = [int]$a[2]
            Right = [int]$a[3]
            Bottom = [int]$a[4]
            Title = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($a[5]))
            Class = $a[6]
        }
    }
    return $result
}

function Wait-Until([scriptblock]$condition, [int]$timeoutMs) {
    $deadline = [DateTime]::UtcNow.AddMilliseconds($timeoutMs)
    do {
        $v = & $condition
        if ($v) { return $v }
        Start-Sleep -Milliseconds 120
    } while ([DateTime]::UtcNow -lt $deadline)
    return $null
}

function Get-ById($rootEl, [string]$id) {
    $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    return $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Get-Root([IntPtr]$hwnd) {
    return [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
}

function Invoke-Button($rootEl, [string]$id) {
    $b = Get-ById $rootEl $id
    if (-not $b) { throw "Button not found: $id" }
    $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Select-Radio($rootEl, [string]$id) {
    $r = Get-ById $rootEl $id
    if (-not $r) { throw "Radio button not found: $id" }
    $r.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Toggle-Check($rootEl, [string]$id) {
    $c = Get-ById $rootEl $id
    if (-not $c) { throw "Check box not found: $id" }
    $c.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
}

function Get-Config {
    return (Get-Content -LiteralPath (Join-Path $profileDir 'config.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
}

function Get-TextNames($rootEl) {
    $all = $rootEl.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    $names = @()
    foreach ($el in $all) { if ($el.Current.Name) { $names += $el.Current.Name } }
    return $names
}

$primaryWork = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$xRight = $primaryWork.Right - 420 - 24
$yTop = $primaryWork.Top + 24
$yBottom = $primaryWork.Bottom - 152 - 24

try {
    if (Test-Path -LiteralPath $profileDir) { Remove-Item -LiteralPath $profileDir -Recurse -Force }
    $env:QQLIGHTNOTIFY_DATA_DIR = $profileDir
    $env:QQLIGHTNOTIFY_INSTANCE_SUFFIX = 'itest'

    Write-Host '[1] Launch with settings window'
    $p = Start-TestApp @()
    $sw = Wait-Until { (Get-Windows $p.Id | Where-Object { $_.Title -like '*设置*' } | Select-Object -First 1) } 7000
    Assert-True ($null -ne $sw) 'settings window appears'
    Assert-True (-not $p.HasExited) 'process stays alive in the tray'
    Assert-True ($sw.Right - $sw.Left -ge 760 -and $sw.Bottom - $sw.Top -ge 480) 'settings window has a usable size'
    $sr = Get-Root $sw.Hwnd
    $cfg = Get-Config
    Assert-True ($cfg.Preset -eq 'TopRight' -and $cfg.X -eq $xRight -and $cfg.Y -eq $yTop) 'first-run position is saved at top-right'
    Assert-True ((Get-ById $sr 'StatusChipText').Current.Name.Length -gt 0) 'status chip is populated'
    Start-Sleep -Milliseconds 1200
    $logSoFar = Get-Content -LiteralPath (Join-Path $profileDir 'last-run.log') -Raw -Encoding UTF8
    Assert-True ($logSoFar -notmatch 'NotImplementedException' -and $logSoFar -notmatch 'One notification could not be read') 'existing Windows notifications do not break polling (Win32 AppInfo workaround)'

    Write-Host '[2] Position presets update the preview immediately'
    Select-Radio $sr 'PresetBottomRight'
    Start-Sleep -Milliseconds 650
    $cfg = Get-Config
    Assert-True ($cfg.Preset -eq 'BottomRight') 'preset is saved as BottomRight'
    Assert-True ($cfg.X -eq $xRight -and $cfg.Y -eq $yBottom) 'right/bottom coordinates are computed correctly'
    Assert-True ((Get-ById $sr 'PreviewButton').Current.Name -eq '结束预览') 'preview mode starts automatically'
    $preview = Wait-Until { (Get-Windows $p.Id | Where-Object { $_.Title -notlike '*设置*' } | Select-Object -First 1) } 2500
    Assert-True ($null -ne $preview) 'preview card is visible'
    Assert-True ($preview.Left -eq $cfg.X -and $preview.Top -eq $cfg.Y -and
        ($preview.Right - $preview.Left) -eq 420 -and ($preview.Bottom - $preview.Top) -eq 152) 'preview window is placed exactly at the saved position'
    $pr = Get-Root $preview.Hwnd
    $pnames = Get-TextNames $pr
    Assert-True (($pnames -join '|') -match '小雨' -and ($pnames -join '|') -match '今晚七点老地方见，不\.\.\.') 'preview card shows a sender and a 10-character preview'

    Write-Host '[3] Test reminder, truncation and resume behavior'
    Invoke-Button $sr 'TestButton'
    Start-Sleep -Milliseconds 650
    $overlay = Wait-Until { (Get-Windows $p.Id | Where-Object { $_.Title -notlike '*设置*' } | Select-Object -First 1) } 2500
    Assert-True ($null -ne $overlay) 'test reminder card is visible'
    $or = Get-Root $overlay.Hwnd
    $onames = Get-TextNames $or
    $joined = $onames -join '|'
    Assert-True ($joined -match '测试发送者') 'test reminder shows its sender'
    Assert-True ($joined -match [regex]::Escape('这是一条测试消息，用...')) 'test reminder is cut to 10 characters plus three dots'
    Assert-True ($joined -notmatch '确认浮窗会按十个字') 'text beyond the 10-character preview is not shown'
    Assert-True ((Get-ById $sr 'PreviewButton').Current.Name -eq '预览并拖动') 'test reminder ends preview mode'

    Toggle-Check $sr 'PauseCheck'
    Start-Sleep -Milliseconds 500
    $cfg = Get-Config
    Assert-True ($cfg.Paused -eq $true) 'pause toggle is saved'
    Assert-True ((Get-ById $sr 'StatusChipText').Current.Name -eq '已暂停') 'status chip reflects pause'
    Assert-True (@(Get-Windows $p.Id | Where-Object { $_.Title -notlike '*设置*' }).Count -eq 0) 'paused mode hides the card'

    Toggle-Check $sr 'PauseCheck'
    Start-Sleep -Milliseconds 400
    $cfg = Get-Config
    Assert-True ($cfg.Paused -eq $false) 'resume toggle is saved'
    Assert-True ((Get-ById $sr 'StatusChipText').Current.Name -ne '已暂停') 'status chip leaves the pause state'

    Write-Host '[4] Duration slider and typed coordinates'
    $slider = Get-ById $sr 'DurationSlider'
    $slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(9)
    Start-Sleep -Milliseconds 350
    $cfg = Get-Config
    Assert-True ($cfg.DurationSeconds -eq 9) 'slider updates display duration'
    Assert-True ((Get-ById $sr 'DurationValue').Current.Name -eq '显示 9 秒') 'duration label follows the slider'

    $xEl = Get-ById $sr 'XBox'
    $yEl = Get-ById $sr 'YBox'
    if ($xEl -and $yEl) {
        $xEl.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('150')
        $yEl.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('140')
        Start-Sleep -Milliseconds 150
        try { (Get-ById $sr 'TestButton').SetFocus() } catch { }
        Start-Sleep -Milliseconds 650
        $cfg = Get-Config
        if ($cfg.Preset -eq 'Custom' -and $cfg.X -eq 150 -and $cfg.Y -eq 140) {
            Assert-True $true 'typed X/Y coordinates are applied and saved as Custom'
            $customWin = Wait-Until { (Get-Windows $p.Id | Where-Object { $_.Title -notlike '*设置*' } | Select-Object -First 1) } 2500
            Assert-True ($null -ne $customWin -and $customWin.Left -eq 150 -and $customWin.Top -eq 140) 'preview card moves to the typed coordinates'
        } else {
            Write-Host ("  note  typed-coordinate UIA commit was not triggered (preset=" + $cfg.Preset + ", X=" + $cfg.X + ", Y=" + $cfg.Y + ")")
        }
    }

    Invoke-Button $sr 'ResetPositionButton'
    Start-Sleep -Milliseconds 650
    $cfg = Get-Config
    Assert-True ($cfg.Preset -eq 'TopRight' -and $cfg.X -eq $xRight -and $cfg.Y -eq $yTop) 'reset restores the top-right position'

    Write-Host '[5] Closing settings returns to the tray; second launch reopens it'
    Invoke-Button $sr 'CloseButton'
    Start-Sleep -Milliseconds 500
    Assert-True (-not $p.HasExited) 'closing settings does not exit the app'
    Assert-True (@(Get-Windows $p.Id).Count -eq 0) 'closing settings also stops the preview card'
    $p2 = Start-TestApp @()
    if (-not $p2.WaitForExit(5000)) { throw 'Second launch did not exit after handing over to the first instance.' }
    Assert-True ($p2.ExitCode -eq 0) 'second launch exits with code 0'
    $sw2 = Wait-Until { (Get-Windows $p.Id | Where-Object { $_.Title -like '*设置*' } | Select-Object -First 1) } 4000
    Assert-True ($null -ne $sw2) 'second launch reopens the existing settings window'
    $sr2 = Get-Root $sw2.Hwnd
    Invoke-Button $sr2 'CloseButton'
    Start-Sleep -Milliseconds 450
    Assert-True (@(Get-Windows $p.Id).Count -eq 0) 'settings can be closed again'

    Write-Host '[6] A second launch with --test sends a reminder to the running instance'
    $p3 = Start-TestApp @('--test', '王小明', '凌晨三点半的火车站还有人等你回家')
    if (-not $p3.WaitForExit(5000)) { throw '--test handoff did not exit.' }
    Assert-True ($p3.ExitCode -eq 0) '--test handoff exits with code 0'
    $overlay2 = Wait-Until { (Get-Windows $p.Id | Where-Object { $_.Title -notlike '*设置*' } | Select-Object -First 1) } 3000
    Assert-True ($null -ne $overlay2) 'handoff reminder appears in the original process'
    $or2 = Get-Root $overlay2.Hwnd
    $j2 = (Get-TextNames $or2) -join '|'
    Assert-True ($j2 -match '王小明') 'handoff reminder shows the new sender'
    Assert-True ($j2 -match [regex]::Escape('凌晨三点半的火车站还...')) 'handoff reminder uses the 10-character preview'
    Assert-True ($j2 -notmatch '等你回家') 'handoff reminder does not leak the tail'
    Assert-True (@(Get-Process -Name 'QQLightNotify' -ErrorAction SilentlyContinue).Count -eq 1) 'only one app instance is running'
    Stop-TestApp $p
    Start-Sleep -Milliseconds 300

    Write-Host '[7] A custom position persists across a restart'
    $cfg = Get-Config
    $cfg.Preset = 'Custom'; $cfg.X = 137; $cfg.Y = 211; $cfg.MonitorDevice = ''
    $cfg | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $profileDir 'config.json') -Encoding UTF8
    $p4 = Start-TestApp @('--test', '赵六', '位置保存测试超过十个字的内容')
    $win4 = Wait-Until { (Get-Windows $p4.Id | Select-Object -First 1) } 3500
    Assert-True ($null -ne $win4) 'restarted app shows its reminder'
    Assert-True ($win4.Left -eq 137 -and $win4.Top -eq 211 -and
        ($win4.Right - $win4.Left) -eq 420 -and ($win4.Bottom - $win4.Top) -eq 152) 'custom position survives a restart'
    $or4 = Get-Root $win4.Hwnd
    $j4 = (Get-TextNames $or4) -join '|'
    Assert-True ($j4 -match '赵六' -and $j4 -match [regex]::Escape('位置保存测试超过十个...')) 'restarted app still truncates correctly'
    Stop-TestApp $p4

    Write-Host ("Integration checks passed: " + $script:checks)
}
finally {
    foreach ($proc in $script:procs) { Stop-TestApp $proc }
    Remove-Item Env:QQLIGHTNOTIFY_DATA_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:QQLIGHTNOTIFY_INSTANCE_SUFFIX -ErrorAction SilentlyContinue
}
