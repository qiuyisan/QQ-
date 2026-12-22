#requires -version 5.1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$bin = Join-Path $root 'tests\bin'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$out = Join-Path $bin 'QQLightNotify.Tests.exe'
$argsList = @(
    '/nologo', '/target:exe', '/platform:x64', '/optimize+', '/debug-', '/langversion:5',
    ('/out:' + $out),
    ('/r:' + (Join-Path $fw 'System.dll')),
    ('/r:' + (Join-Path $fw 'System.Core.dll')),
    ('/r:' + (Join-Path $fw 'System.Drawing.dll')),
    ('/r:' + (Join-Path $fw 'System.Data.dll')),
    ('/r:' + (Join-Path $fw 'System.Xml.dll')),
    ('/r:' + (Join-Path $fw 'System.Runtime.Serialization.dll')),
    (Join-Path $root 'src\Models.cs'),
    (Join-Path $root 'src\Core.cs'),
    (Join-Path $root 'src\Native.cs'),
    (Join-Path $root 'src\NotificationSourceIndex.cs'),
    (Join-Path $root 'tests\TestHarness.cs')
)
& $csc @argsList
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
$profile = Join-Path $bin 'test-profile'
if (Test-Path -LiteralPath $profile) { Remove-Item -LiteralPath $profile -Recurse -Force }
$env:QQLIGHTNOTIFY_DATA_DIR = $profile
& $out
if ($LASTEXITCODE -ne 0) {
    $report = Join-Path $bin 'test-report.txt'
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report -Encoding UTF8 }
    throw "Unit tests failed with exit code $LASTEXITCODE"
}
Remove-Item Env:QQLIGHTNOTIFY_DATA_DIR -ErrorAction SilentlyContinue
Write-Host 'All unit tests passed.'
