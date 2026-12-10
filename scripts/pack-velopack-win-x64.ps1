[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$PublishDir = "",
    [string]$ReleasesDir = "",
    [switch]$SkipPublish,
    [string]$RepoUrl = "",
    [string]$GithubToken = "",
    [string]$SignParams = ""
)

$ErrorActionPreference = "Stop"

$RepoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))

if ([string]::IsNullOrWhiteSpace($Version)) {
    $gitTag = (& git -C $RepoRoot describe --tags --abbrev=0 --match "v*" 2>$null)
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($gitTag)) {
        $Version = $gitTag.Trim().TrimStart('v', 'V')
    }
    else {
        $Version = "0.1.0"
    }
}
else {
    $Version = $Version.Trim().TrimStart('v', 'V')
}

if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$') {
    throw "Invalid version '$Version'. Expected a value such as 0.1.0 or 0.1.0-beta.1."
}

if ([string]::IsNullOrWhiteSpace($PublishDir)) {
    $PublishDir = Join-Path $RepoRoot "artifacts\publish\win-x64"
}
else {
    $PublishDir = [System.IO.Path]::GetFullPath($PublishDir)
}

if ([string]::IsNullOrWhiteSpace($ReleasesDir)) {
    $ReleasesDir = Join-Path $RepoRoot "artifacts\releases\win-x64"
}
else {
    $ReleasesDir = [System.IO.Path]::GetFullPath($ReleasesDir)
}

Write-Host "=== WSL Squad Velopack Packaging (win-x64) ===" -ForegroundColor Cyan
Write-Host "Version     : $Version"
Write-Host "Publish Dir : $PublishDir"
Write-Host "Releases Dir: $ReleasesDir"

if (-not $SkipPublish) {
    $publishScript = Join-Path $PSScriptRoot "publish-win-x64.ps1"
    & $publishScript -Version $Version -OutputDir $PublishDir
}
elseif (-not (Test-Path (Join-Path $PublishDir "wsl-squad.gui.exe"))) {
    throw "Published directory is invalid or incomplete: $PublishDir"
}

Write-Host "`n[Velopack 1/3] Restoring vpk local tool..."
Push-Location $RepoRoot
try {
    & dotnet tool restore
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet tool restore failed with exit code $LASTEXITCODE."
    }

    if (Test-Path $ReleasesDir) {
        Remove-Item -Recurse -Force $ReleasesDir
    }
    New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

    if (-not [string]::IsNullOrWhiteSpace($RepoUrl)) {
        Write-Host "`n[Velopack 2/3] Downloading previous releases for delta generation..."
        $downloadArgs = @(
            "vpk", "download", "github",
            "--repoUrl", $RepoUrl,
            "--outputDir", $ReleasesDir
        )
        if (-not [string]::IsNullOrWhiteSpace($GithubToken)) {
            $downloadArgs += @("--token", $GithubToken)
        }

        & dotnet @downloadArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Host "[Info] No previous Velopack release found; continuing without delta packages." -ForegroundColor Yellow
        }
    }
    else {
        Write-Host "`n[Velopack 2/3] Skipping previous release download (-RepoUrl not specified)."
    }

    $iconPath = Join-Path $RepoRoot "Assets\app.ico"
    if (-not (Test-Path $iconPath)) {
        throw "Application icon not found: $iconPath"
    }

    Write-Host "`n[Velopack 3/3] Packing Velopack installer and update packages..."
    $packArgs = @(
        "vpk", "pack",
        "--packId", "WslSquad",
        "--packTitle", "WSL Squad",
        "--packAuthors", "JustVNRR",
        "--packVersion", $Version,
        "--packDir", $PublishDir,
        "--mainExe", "wsl-squad.gui.exe",
        "--icon", $iconPath,
        "--runtime", "win-x64",
        "--outputDir", $ReleasesDir
    )

    if (-not [string]::IsNullOrWhiteSpace($SignParams)) {
        $packArgs += @("--signParams", $SignParams)
    }

    & dotnet @packArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet vpk pack failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

$expectedFiles = @(
    "WslSquad-win-Setup.exe",
    "WslSquad-win-Portable.zip",
    "WslSquad-$Version-full.nupkg",
    "releases.win.json"
)

foreach ($file in $expectedFiles) {
    $fullPath = Join-Path $ReleasesDir $file
    if (-not (Test-Path $fullPath)) {
        throw "Expected Velopack artifact missing: $fullPath"
    }
}

Write-Host "`n[OK] Velopack artifacts ready in: $ReleasesDir" -ForegroundColor Green
Get-ChildItem -Path $ReleasesDir | Select-Object Name, Length | Format-Table -AutoSize
