param(
    [string]$SourceDirectoryPath,
    [string]$Version,
    [string]$OutputRoot,
    [string]$ArtifactName,
    [string]$AppName = "FlowEncode",
    [string]$DisplayName = "FlowEncode",
    [string]$Publisher = "frankie1024",
    [string]$PublisherUrl = "https://github.com/frankie1024/FlowEncode"
)

$ErrorActionPreference = "Stop"

function Resolve-PathOrThrow {
    param(
        [string]$Path,
        [string]$Label,
        [string]$RepositoryRoot
    )

    $resolved = if ([System.IO.Path]::IsPathRooted($Path)) {
        $Path
    }
    else {
        Join-Path $RepositoryRoot $Path
    }

    if (-not (Test-Path $resolved)) {
        throw "$Label not found: $resolved"
    }

    return $resolved
}

function Resolve-IsccPath {
    $command = Get-Command iscc.exe -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )

    foreach ($candidate in $candidates) {
        if (Test-Path $candidate) {
            return $candidate
        }
    }

    throw "ISCC.exe was not found. Install Inno Setup 6 before building release assets."
}

function Resolve-VersionInfoVersion {
    param([string]$Text)

    if ($Text -match '^(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?:\.(?<revision>\d+)|-(?:alpha|beta|rc)\.(?<pre>\d+))?$') {
        $revision = if ($Matches["revision"]) { $Matches["revision"] } elseif ($Matches["pre"]) { $Matches["pre"] } else { "0" }
        return "{0}.{1}.{2}.{3}" -f $Matches["major"], $Matches["minor"], $Matches["patch"], $revision
    }

    throw "VersionInfoVersion could not be resolved from version '$Text'."
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$commonScript = Resolve-PathOrThrow -Path "scripts\release-artifact-common.ps1" -Label "Common release helper script" -RepositoryRoot $repoRoot
$installerArtScript = Resolve-PathOrThrow -Path "scripts\export-installer-art.ps1" -Label "Installer art export script" -RepositoryRoot $repoRoot
$installerScriptPath = Resolve-PathOrThrow -Path "installer\FlowEncode.iss" -Label "Installer script" -RepositoryRoot $repoRoot
$generatedInstallerAssetsRoot = Join-Path $repoRoot "installer\assets"
$wizardImagePath = Join-Path $generatedInstallerAssetsRoot "WizardImage.png"
$wizardSmallImagePath = Join-Path $generatedInstallerAssetsRoot "WizardSmallImage.png"
$setupIconPath = Resolve-PathOrThrow -Path "FlowEncode\Assets\SetupIcon.ico" -Label "Setup icon" -RepositoryRoot $repoRoot
$isccPath = Resolve-IsccPath

. $commonScript

if ([string]::IsNullOrWhiteSpace($SourceDirectoryPath)) {
    throw "SourceDirectoryPath is required."
}

if ([string]::IsNullOrWhiteSpace($Version)) {
    throw "Version is required."
}

$resolvedSourceDirectoryPath = Resolve-PathOrThrow -Path $SourceDirectoryPath -Label "Release source directory" -RepositoryRoot $repoRoot
$resolvedOutputRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    Join-Path $repoRoot "artifacts\release"
}
else {
    if ([System.IO.Path]::IsPathRooted($OutputRoot)) {
        $OutputRoot
    }
    else {
        Join-Path $repoRoot $OutputRoot
    }
}

$resolvedArtifactName = if ([string]::IsNullOrWhiteSpace($ArtifactName)) {
    "FlowEncode_Setup_v$Version"
}
else {
    $ArtifactName
}

$stagingParent = Join-Path $resolvedOutputRoot ".installer-staging"
$stagingRoot = Join-Path $stagingParent $resolvedArtifactName
$resolvedStagingParent = [System.IO.Path]::GetFullPath($stagingParent).TrimEnd('\', '/')
$resolvedStagingRoot = [System.IO.Path]::GetFullPath($stagingRoot).TrimEnd('\', '/')
if (-not $resolvedStagingRoot.StartsWith($resolvedStagingParent + '\', [System.StringComparison]::OrdinalIgnoreCase) -or
    [System.IO.Path]::GetDirectoryName($resolvedStagingRoot) -ne $resolvedStagingParent) {
    throw "Unsafe installer staging directory: $resolvedStagingRoot"
}
if ((Test-Path -LiteralPath $resolvedStagingRoot) -and ((Get-Item -LiteralPath $resolvedStagingRoot).Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
    throw "Installer staging directory is a reparse point: $resolvedStagingRoot"
}
$payloadRoot = Join-Path $stagingRoot "payload"
$outputExePath = Join-Path $resolvedOutputRoot "$resolvedArtifactName.exe"
$versionInfoVersion = Resolve-VersionInfoVersion -Text $Version

New-Item -ItemType Directory -Path $resolvedOutputRoot -Force | Out-Null
New-Item -ItemType Directory -Path $generatedInstallerAssetsRoot -Force | Out-Null

& $installerArtScript
if (-not $?) {
    throw "export-installer-art.ps1 failed."
}

$wizardImagePath = Resolve-PathOrThrow -Path $wizardImagePath -Label "Wizard image" -RepositoryRoot $repoRoot
$wizardSmallImagePath = Resolve-PathOrThrow -Path $wizardSmallImagePath -Label "Wizard small image" -RepositoryRoot $repoRoot

if (Test-Path $outputExePath) {
    Remove-Item -Path $outputExePath -Force
}

if (Test-Path $stagingRoot) {
    Remove-Item -LiteralPath $resolvedStagingRoot -Recurse -Force
}

New-Item -ItemType Directory -Path $payloadRoot -Force | Out-Null

try {
    Copy-Item -Path (Join-Path $resolvedSourceDirectoryPath "*") -Destination $payloadRoot -Recurse -Force
    Sanitize-ReleaseLayout -RootPath $payloadRoot

    & $isccPath `
        "/Qp" `
        "/DSourceDir=$payloadRoot" `
        "/DOutputDir=$resolvedOutputRoot" `
        "/DOutputBaseName=$resolvedArtifactName" `
        "/DAppName=$AppName" `
        "/DAppDisplayName=$DisplayName" `
        "/DAppPublisher=$Publisher" `
        "/DAppPublisherUrl=$PublisherUrl" `
        "/DAppVersion=$Version" `
        "/DAppVersionInfo=$versionInfoVersion" `
        "/DAppExeName=${AppName}.exe" `
        "/DSetupIconFile=$setupIconPath" `
        "/DWizardImageFile=$wizardImagePath" `
        "/DWizardSmallImageFile=$wizardSmallImagePath" `
        $installerScriptPath
}
finally {
    if (Test-Path $stagingRoot) {
        Remove-Item -LiteralPath $resolvedStagingRoot -Recurse -Force -ErrorAction SilentlyContinue
    }

    if (Test-Path $stagingParent) {
        $remainingItems = Get-ChildItem -Path $stagingParent -Force -ErrorAction SilentlyContinue
        if (($remainingItems | Measure-Object).Count -eq 0) {
            Remove-Item -Path $stagingParent -Force -ErrorAction SilentlyContinue
        }
    }
}

if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path $outputExePath)) {
    throw "Installer was not generated: $outputExePath"
}

Write-Host "Installer artifact ready: $outputExePath"
