[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$Version = "",
    [string]$OutputDir = ""
)

$ErrorActionPreference = "Stop"

$Version = $Version.Trim()

if ($Version.StartsWith("v", [System.StringComparison]::OrdinalIgnoreCase)) {
    $Version = $Version.Substring(1)
}

if ($Version -and $Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$') {
    throw "Invalid version '$Version'. Expected a value such as 0.1.0 or 0.1.0-beta.1."
}

$RepoRoot = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $RepoRoot "artifacts\publish\win-x64"
}
else {
    $OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
}

$CliStageDir = Join-Path $RepoRoot "artifacts\publish\_cli-stage"

if (Test-Path $OutputDir) {
    Remove-Item $OutputDir -Recurse -Force
}

if (Test-Path $CliStageDir) {
    Remove-Item $CliStageDir -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$common = @(
    "-c", $Configuration,
    "-r", $Runtime,
    "--self-contained", "true",
    "-p:PublishSingleFile=false",
    "-p:DebugSymbols=false",
    "-p:DebugType=None",
    "-p:PublishDocumentationFiles=false",
    "-p:PublishReferencesDocumentationFiles=false",
    "-p:PublishReferencesSymbols=false"
)

if ($Version) {
    $common += @("-p:Version=$Version")
}

function Publish-Project {
    param(
        [string]$Name,
        [string]$Project,
        [string]$Destination
    )

    Write-Host "Publishing $Name..."
    $arguments = @("publish", (Join-Path $RepoRoot $Project)) + $common + @("-o", $Destination)
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Name publish failed."
    }
}

try {
    Publish-Project "GUI" "src/wsl-squad.UI.Wpf/wsl-squad.UI.Wpf.csproj" $OutputDir
    Publish-Project "CLI" "src/wsl-squad.UI.Cli/wsl-squad.UI.Cli.csproj" $CliStageDir

    $cliCoreFiles = @(
        "wsl-squad.cli.exe",
        "wsl-squad.cli.dll",
        "wsl-squad.cli.deps.json",
        "wsl-squad.cli.runtimeconfig.json"
    )

    foreach ($fileName in $cliCoreFiles) {
        $srcFile = Join-Path $CliStageDir $fileName
        if (-not (Test-Path $srcFile)) {
            throw "Missing CLI publish artifact: $srcFile"
        }
        Copy-Item -Path $srcFile -Destination (Join-Path $OutputDir $fileName) -Force
    }

    Get-ChildItem -Path $CliStageDir -File | ForEach-Object {
        $target = Join-Path $OutputDir $_.Name
        if (-not (Test-Path $target)) {
            Copy-Item -Path $_.FullName -Destination $target -Force
        }
    }

    $cmdSource = Join-Path $PSScriptRoot "wsl-squad.cmd"
    if (-not (Test-Path $cmdSource)) {
        throw "CLI wrapper script not found: $cmdSource"
    }
    Copy-Item -Path $cmdSource -Destination (Join-Path $OutputDir "wsl-squad.cmd") -Force
}
finally {
    if (Test-Path $CliStageDir) {
        Remove-Item $CliStageDir -Recurse -Force
    }
}

foreach ($required in @("wsl-squad.gui.exe", "wsl-squad.cli.exe", "wsl-squad.cmd")) {
    $path = Join-Path $OutputDir $required
    if (-not (Test-Path $path)) {
        throw "Expected published file missing: $path"
    }
}

Write-Host ""
Write-Host "Published self-contained win-x64 build to $OutputDir"
Write-Host "  GUI    : $(Join-Path $OutputDir 'wsl-squad.gui.exe')"
Write-Host "  CLI    : $(Join-Path $OutputDir 'wsl-squad.cli.exe')"
Write-Host "  Wrapper: $(Join-Path $OutputDir 'wsl-squad.cmd')"
