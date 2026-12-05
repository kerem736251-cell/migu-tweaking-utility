# Builds the installer (version from Directory.Build.props plus a build number) and publishes it for the in-app updater.
# Every installed copy sees the new version at its next start (or via Settings > Check for updates), downloads it,
# checks the SHA-256 and installs it silently.
#
# Needs: .NET 8 SDK, Inno Setup 6, Node.js, and a Cloudflare login (npx wrangler login).
# Usage (from the repo root):  powershell -ExecutionPolicy Bypass -File scripts\release.ps1 [-Notes "What changed"] [-NotesDe "Was neu ist"]
param([string]$Notes = "Improvements and new tweaks.", [string]$NotesDe = "Verbesserungen und neue Tweaks.")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

[xml]$props = Get-Content 'Directory.Build.props'
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { throw 'No <Version> in Directory.Build.props' }
# The shown version stays the same; the build number (commit count) makes every release newer than the last.
$build = [int](git rev-list --count HEAD)
$full = "$version.$build"
Write-Host "Releasing $full" -ForegroundColor Cyan

# 1. Build (a running copy of the app locks its DLLs, so close it first)
Get-Process MiguTweakingUtility -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "Closing running app (PID $($_.Id))"; $_ | Stop-Process -Force }
Start-Sleep -Milliseconds 500
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
dotnet publish src\Migu.App -c Release -r win-x64 --self-contained true -o publish -p:BuildNumber=$build
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

# 2. Installer
$iscc = @(
  (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
  Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup*', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup*' -ErrorAction SilentlyContinue | ForEach-Object { if ($_.InstallLocation) { Join-Path $_.InstallLocation 'ISCC.exe' } }
  Get-ChildItem "${env:ProgramFiles(x86)}\Inno Setup*", "$env:ProgramFiles\Inno Setup*", "$env:LOCALAPPDATA\Programs\Inno Setup*" -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName 'ISCC.exe' }
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup (ISCC.exe) not found. Install it from https://jrsoftware.org/isdl.php' }
& $iscc "/DAppVersion=$version" "/DAppBuild=$full" installer\MiguTweakingUtility.iss
if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' }
$file = "MiguTweakingUtility-Setup-$full.exe"
$path = Join-Path $root "release\$file"
$sha = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "Installer: $path`nSHA-256:   $sha"

# 3. Upload and announce (the bucket is created once; an existing bucket is fine)
Set-Location backend
# wrangler writes progress to stderr; with 'Stop' Windows PowerShell would treat that as a failure, so rely on exit codes here.
$ErrorActionPreference = 'Continue'
$out = (& npx.cmd wrangler r2 bucket create migu-releases 2>&1 | Out-String)
if ($out -match '10042|enable R2') { throw 'R2 is not enabled for this Cloudflare account. Open dash.cloudflare.com > R2 Object Storage, enable it once (free up to 10 GB), then run this script again.' }
if ($LASTEXITCODE -ne 0 -and $out -notmatch 'already exists|10004') { Write-Host $out; throw 'Creating the R2 bucket failed' }
npx.cmd wrangler r2 object put "migu-releases/$file" --file "$path" --content-type application/octet-stream --remote
if ($LASTEXITCODE -ne 0) { throw 'Upload to R2 failed' }
$manifest = @{ version = $full; file = $file; sha256 = $sha; releaseDate = (Get-Date -Format 'yyyy-MM-dd'); notes = @{ en = $Notes; de = $NotesDe } } | ConvertTo-Json -Compress
$tmp = New-TemporaryFile
[IO.File]::WriteAllText($tmp, $manifest)
npx.cmd wrangler kv key put --binding SESSIONS release:latest --path "$tmp" --remote
if ($LASTEXITCODE -ne 0) { throw 'Writing release:latest failed' }
Remove-Item $tmp
Set-Location $root
Write-Host "Done. Check: https://migu-backend.kerem736251.workers.dev/v1/app/latest" -ForegroundColor Green
