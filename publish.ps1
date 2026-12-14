# Builds the portable single-file Veil.exe into publish/ (self-contained, ReadyToRun, compressed).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$outDir = Join-Path $PSScriptRoot 'publish'
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }

$sw = [System.Diagnostics.Stopwatch]::StartNew()
dotnet publish src/Veil.App -c Release -p:PublishProfile=win-x64 -o $outDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
$sw.Stop()

Write-Host ''
Write-Host ("Published in {0:N1} s" -f $sw.Elapsed.TotalSeconds)
Get-ChildItem $outDir -File | ForEach-Object {
    Write-Host ("{0,-20} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB))
}

$exe = Join-Path $outDir 'Veil.exe'
if (-not (Test-Path $exe)) { throw 'Veil.exe was not produced.' }
$info = (Get-Item $exe).VersionInfo
Write-Host ''
Write-Host "ProductVersion: $($info.ProductVersion)"
Write-Host "CompanyName:    $($info.CompanyName)"
