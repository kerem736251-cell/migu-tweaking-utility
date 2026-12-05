# Builds the installer (version from Directory.Build.props plus a build number) and publishes it for the in-app updater.
# Every installed copy sees the new version at its next start (or via Settings > Check for updates), downloads it,
# checks the SHA-256 and installs it silently.
#
# Needs: .NET 8 SDK, Inno Setup, Node.js, a Cloudflare login (npx wrangler login) and a GitHub login (git push works).
# Usage (from the repo root):  powershell -ExecutionPolicy Bypass -File scripts\release.ps1 [-Notes "What changed"] [-NotesDe "Was neu ist"]
param([string]$Notes = "Improvements and new tweaks.", [string]$NotesDe = "Verbesserungen und neue Tweaks.", [string]$Repo = "")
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

# 3. Upload to GitHub Releases in a public repo that only holds installers (the code repo stays private).
# Token: $env:GITHUB_TOKEN, else the GitHub CLI, else the login git already uses for push (Git Credential Manager).
$token = $env:GITHUB_TOKEN
if (-not $token -and (Get-Command gh -ErrorAction SilentlyContinue)) { $token = (gh auth token 2>$null) }
if (-not $token) {
  $cred = "protocol=https`nhost=github.com`n`n" | git credential fill 2>$null
  $token = ($cred | Where-Object { $_ -like 'password=*' } | Select-Object -First 1) -replace '^password=', ''
}
if (-not $token) { throw 'No GitHub login found. Run "git push" once (it signs you in) or set $env:GITHUB_TOKEN, then run this script again.' }
$gh = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json'; 'X-GitHub-Api-Version' = '2022-11-28'; 'User-Agent' = 'migu-release' }

if (-not $Repo) {
  $owner = (Invoke-RestMethod https://api.github.com/user -Headers $gh).login
  $Repo = "$owner/migu-releases"
}
try { Invoke-RestMethod "https://api.github.com/repos/$Repo" -Headers $gh | Out-Null }
catch {
  Write-Host "Creating public repo $Repo for the installers"
  $body = @{ name = ($Repo -split '/')[1]; private = $false; auto_init = $true; description = 'Installers for Migu Tweaking Utility (used by the in-app updater).' } | ConvertTo-Json
  Invoke-RestMethod https://api.github.com/user/repos -Method Post -Headers $gh -Body $body -ContentType 'application/json' | Out-Null
  Start-Sleep 3
}

$tag = "v$full"
$relBody = @{ tag_name = $tag; name = "Migu Tweaking Utility $full"; body = "$Notes`n`n$NotesDe"; draft = $false; prerelease = $false } | ConvertTo-Json
try { $rel = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases/tags/$tag" -Headers $gh }
catch { $rel = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases" -Method Post -Headers $gh -Body $relBody -ContentType 'application/json' }
$existing = $rel.assets | Where-Object { $_.name -eq $file }
if ($existing) { Invoke-RestMethod "https://api.github.com/repos/$Repo/releases/assets/$($existing.id)" -Method Delete -Headers $gh | Out-Null }
Write-Host "Uploading $file to $Repo ..."
$asset = Invoke-RestMethod "https://uploads.github.com/repos/$Repo/releases/$($rel.id)/assets?name=$file" -Method Post -Headers $gh -InFile $path -ContentType 'application/octet-stream'
$url = $asset.browser_download_url
Write-Host "Download URL: $url"

# 4. Tell the backend about it (no Worker deploy needed for new releases)
Set-Location backend
$ErrorActionPreference = 'Continue'   # wrangler writes progress to stderr; rely on its exit code
$manifest = @{ version = $full; url = $url; sha256 = $sha; releaseDate = (Get-Date -Format 'yyyy-MM-dd'); notes = @{ en = $Notes; de = $NotesDe } } | ConvertTo-Json -Compress
$tmp = New-TemporaryFile
[IO.File]::WriteAllText($tmp, $manifest)
npx.cmd wrangler kv key put --binding SESSIONS release:latest --path "$tmp" --remote
if ($LASTEXITCODE -ne 0) { throw 'Writing release:latest failed' }
Remove-Item $tmp
Set-Location $root
Write-Host "Done. Every installed copy updates to $full at its next start. Check: https://migu-backend.kerem736251.workers.dev/v1/app/latest" -ForegroundColor Green
