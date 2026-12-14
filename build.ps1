#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw 'C# compiler not found. .NET Framework 4.x is required.'
}

$exe = Join-Path $here '板子.exe'
$icon = Join-Path $here 'board.ico'
$source = Join-Path $here 'Board.cs'

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output `
    "/out:$exe" "/win32icon:$icon" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    $source
if ($LASTEXITCODE -ne 0) {
    throw "csc failed with exit code $LASTEXITCODE"
}
Write-Host "Built: $exe"
