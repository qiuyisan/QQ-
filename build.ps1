#requires -version 5.1
<#
Builds QQ Light Notify with the C# compiler that ships with .NET Framework 4.8.
No SDK, Node.js, Python or network connection is needed to build the app.
#>
[CmdletBinding()]
param(
    [switch]$NoTest,
    [switch]$Zip
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$dist = Join-Path $root 'dist'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw ".NET Framework 4.8 x64 compiler not found at $csc"
}
if (-not (Test-Path -LiteralPath (Join-Path $src 'ref\Windows.WinMD'))) {
    throw 'Missing WinRT reference metadata in src\ref.'
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null
$outExe = Join-Path $dist 'QQLightNotify.exe'

$sources = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$references = @(
    'System.dll',
    'System.Core.dll',
    'System.Data.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    'System.Xml.dll',
    'System.Xaml.dll',
    'System.Runtime.Serialization.dll',
    'System.Configuration.dll'
)
$argsList = New-Object System.Collections.Generic.List[string]
$argsList.Add('/nologo')
$argsList.Add('/target:winexe')
$argsList.Add('/platform:x64')
$argsList.Add('/optimize+')
$argsList.Add('/debug-')
$argsList.Add('/langversion:5')
$argsList.Add('/warn:4')
$argsList.Add('/nostdlib-')
$argsList.Add('/out:' + $outExe)
$argsList.Add('/win32icon:' + (Join-Path $src 'app.ico'))
$argsList.Add('/win32manifest:' + (Join-Path $src 'app.manifest'))
foreach ($r in $references) {
    $p = Join-Path $fw $r
    if (Test-Path -LiteralPath $p) { $argsList.Add('/r:' + $p) }
    else { $argsList.Add('/r:' + $r) }
}
$argsList.Add('/r:' + (Join-Path $fw 'WPF\PresentationFramework.dll'))
$argsList.Add('/r:' + (Join-Path $fw 'WPF\PresentationCore.dll'))
$argsList.Add('/r:' + (Join-Path $fw 'WPF\WindowsBase.dll'))
$argsList.Add('/r:' + (Join-Path $fw 'System.Runtime.dll'))
$argsList.Add('/r:' + (Join-Path $fw 'System.Runtime.WindowsRuntime.dll'))
$argsList.Add('/r:' + (Join-Path $fw 'System.Runtime.InteropServices.WindowsRuntime.dll'))
$argsList.Add('/r:' + (Join-Path $src 'ref\Windows.WinMD'))
$argsList.Add('/r:' + (Join-Path $src 'ref\Windows.Foundation.UniversalApiContract.winmd'))
$argsList.Add('/r:' + (Join-Path $src 'ref\Windows.Foundation.FoundationContract.winmd'))
$argsList.Add('/resource:' + (Join-Path $src 'OverlayWindow.xaml') + ',OverlayWindow.xaml')
$argsList.Add('/resource:' + (Join-Path $src 'SettingsWindow.xaml') + ',SettingsWindow.xaml')
$argsList.Add('/resource:' + (Join-Path $src 'app.ico') + ',app.ico')
foreach ($s in $sources) { $argsList.Add($s) }

Write-Host 'Compiling QQ Light Notify...'
& $csc @argsList
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $outExe)) {
    throw "csc failed with exit code $LASTEXITCODE"
}
Copy-Item -LiteralPath (Join-Path $src 'app.config') -Destination ($outExe + '.config') -Force
Write-Host ("Built: {0} ({1:N0} bytes)" -f $outExe, (Get-Item -LiteralPath $outExe).Length)

if (-not $NoTest) {
    $testScript = Join-Path $root 'tests\run-tests.ps1'
    if (Test-Path -LiteralPath $testScript) { & $testScript }
}

if ($Zip) {
    $version = '1.0.1'
    $stage = Join-Path $root 'dist\QQLightNotify'
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    Copy-Item -LiteralPath $outExe -Destination $stage
    Copy-Item -LiteralPath ($outExe + '.config') -Destination $stage
    foreach ($p in @(Get-ChildItem -LiteralPath $root -File | Where-Object { $_.Name -match '^(README|USAGE)' })) {
        Copy-Item -LiteralPath $p.FullName -Destination $stage
    }
    $docs = Join-Path $root 'docs'
    if (Test-Path -LiteralPath $docs) {
        Copy-Item -LiteralPath $docs -Destination (Join-Path $stage 'docs') -Recurse
    }
    $zipPath = Join-Path $dist ("QQLightNotify-{0}.zip" -f $version)
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zipPath -CompressionLevel Optimal
    Remove-Item -LiteralPath $stage -Recurse -Force
    Write-Host "Packaged: $zipPath"
}
