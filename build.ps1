$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$distDir = Join-Path $root 'dist'
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir | Out-Null
}

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "未找到 .NET Framework C# 编译器: $csc"
}

$outExe = Join-Path $distDir 'LanCast.exe'
$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName }

Write-Host "正在编译 LanCast.exe ($($sources.Count) 个源文件)..." -ForegroundColor Cyan

$argsList = @(
    '/nologo',
    '/utf8output',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    "/out:$outExe",
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Web.Extensions.dll'
) + $sources

& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

$fi = Get-Item $outExe
Write-Host ("编译成功: {0} ({1:N0} KB)" -f $fi.FullName, ($fi.Length / 1024)) -ForegroundColor Green
