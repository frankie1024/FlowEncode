[CmdletBinding()]
param(
    [Parameter()]
    [string]$Version,

    [Parameter()]
    [string]$InstallerSha256,

    [Parameter()]
    [string]$ReleaseDate,

    [Parameter()]
    [string]$OutputRoot
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repo = 'frankie1024/FlowEncode'
$packageIdentifier = 'frankie1024.FlowEncode'
$schemaVersion = '1.9.0'

if ([string]::IsNullOrWhiteSpace($Version)) {
    $releaseJson = & gh release view --repo $repo --json tagName,publishedAt,assets
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to query latest GitHub release for $repo. Pass -Version and -InstallerSha256 explicitly."
    }

    $release = $releaseJson | ConvertFrom-Json
    $Version = ($release.tagName -replace '^v', '').Trim()
    if ([string]::IsNullOrWhiteSpace($ReleaseDate) -and -not [string]::IsNullOrWhiteSpace($release.publishedAt)) {
        $ReleaseDate = ([DateTimeOffset]::Parse($release.publishedAt)).UtcDateTime.ToString('yyyy-MM-dd')
    }

    if ([string]::IsNullOrWhiteSpace($InstallerSha256)) {
        $setupAsset = $release.assets | Where-Object { $_.name -eq "FlowEncode_Setup_v$Version.exe" } | Select-Object -First 1
        if ($null -ne $setupAsset -and -not [string]::IsNullOrWhiteSpace($setupAsset.digest)) {
            $InstallerSha256 = ($setupAsset.digest -replace '^sha256:', '').Trim().ToUpperInvariant()
        }
    }
}

$Version = ($Version -replace '^v', '').Trim()
if ($Version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw "Invalid version '$Version'. Expected semantic version such as 3.5.0."
}

if ([string]::IsNullOrWhiteSpace($InstallerSha256)) {
    $shaUrl = "https://github.com/$repo/releases/download/v$Version/FlowEncode_Setup_v$Version.exe.sha256"
    $response = Invoke-WebRequest -Uri $shaUrl -UseBasicParsing
    $match = [regex]::Match($response.Content, '[0-9a-fA-F]{64}')
    if (-not $match.Success) {
        throw "Could not parse SHA256 from $shaUrl"
    }
    $InstallerSha256 = $match.Value.ToUpperInvariant()
}
else {
    $InstallerSha256 = $InstallerSha256.Trim().ToUpperInvariant()
}

if ($InstallerSha256 -notmatch '^[0-9A-F]{64}$') {
    throw "InstallerSha256 must be a 64-character hex string."
}

if ([string]::IsNullOrWhiteSpace($ReleaseDate)) {
    $ReleaseDate = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
}

if ([string]::IsNullOrWhiteSpace($OutputRoot)) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $OutputRoot = Join-Path $repoRoot "artifacts\winget\manifests\f\frankie1024\FlowEncode\$Version"
}

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null

$installerUrl = "https://github.com/$repo/releases/download/v$Version/FlowEncode_Setup_v$Version.exe"
$releaseNotesUrl = "https://github.com/$repo/releases/tag/v$Version"

$versionManifest = @"
# Created using scripts/generate-winget-manifest.ps1
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.$schemaVersion.schema.json

PackageIdentifier: $packageIdentifier
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schemaVersion
"@

$installerManifest = @"
# Created using scripts/generate-winget-manifest.ps1
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.$schemaVersion.schema.json

PackageIdentifier: $packageIdentifier
PackageVersion: $Version
Platform:
- Windows.Desktop
MinimumOSVersion: 10.0.17763.0
InstallerType: inno
Scope: machine
InstallModes:
- interactive
- silent
- silentWithProgress
UpgradeBehavior: install
ReleaseDate: $ReleaseDate
AppsAndFeaturesEntries:
- DisplayName: FlowEncode
  Publisher: frankie1024
  DisplayVersion: $Version
  ProductCode: '{679B3447-8856-4CA5-99F4-291221F43274}_is1'
  InstallerType: inno
Installers:
- Architecture: x64
  InstallerUrl: $installerUrl
  InstallerSha256: $InstallerSha256
ManifestType: installer
ManifestVersion: $schemaVersion
"@

$enLocaleManifest = @"
# Created using scripts/generate-winget-manifest.ps1
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.$schemaVersion.schema.json

PackageIdentifier: $packageIdentifier
PackageVersion: $Version
PackageLocale: en-US
Publisher: frankie1024
PublisherUrl: https://github.com/frankie1024
PublisherSupportUrl: https://github.com/$repo/issues
PackageName: FlowEncode
PackageUrl: https://frankie1024.github.io/FlowEncode/
License: GPL-3.0-only
LicenseUrl: https://github.com/$repo/blob/main/LICENSE
ShortDescription: Native WinUI 3 GUI for x264/x265/SVT-AV1, Av1an target-quality encoding, audio transcoding, Blu-ray demux & VSScope.
Description: >-
  FlowEncode is a native Windows x64 WinUI 3 encoding suite uniting x264,
  x265, and SVT-AV1 video encoding, Av1an target-quality auto encoding (VMAF /
  SSIMULACRA2 / Butteraugli), FFVship GPU spot-checks, Dolby Atmos / FLAC / Opus
  audio transcoding, Blu-ray/MKV demuxing, guided one-click toolchain setup, and
  1-click companion VSScope for Rust + Vulkan 1.3 HDR preview, GPU A/B
  comparison, 36-frame auto-diagnosis, Scening, and slow.pics export.
Moniker: flowencode
Tags:
- av1
- av1an
- bdrip
- bluray
- encoding
- ffmpeg
- gui
- hdr
- mkv
- ssimulacra2
- svt-av1
- vapoursynth
- vmaf
- vsscope
- x264
- x265
ReleaseNotesUrl: $releaseNotesUrl
ManifestType: defaultLocale
ManifestVersion: $schemaVersion
"@

$zhLocaleManifest = @"
# Created using scripts/generate-winget-manifest.ps1
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.locale.$schemaVersion.schema.json

PackageIdentifier: $packageIdentifier
PackageVersion: $Version
PackageLocale: zh-CN
Publisher: frankie1024
PublisherUrl: https://github.com/frankie1024
PublisherSupportUrl: https://github.com/$repo/issues
PackageName: FlowEncode
PackageUrl: https://frankie1024.github.io/FlowEncode/
License: GPL-3.0-only
LicenseUrl: https://github.com/$repo/blob/main/LICENSE
ShortDescription: 一站式 Windows x64 WinUI 3 视频压制、Av1an 目标画质编码、蓝光解复用与音频转码前端。
Description: >-
  FlowEncode 是面向 Windows x64 的原生 WinUI 3 压制套件，整合 x264、x265 与 SVT-AV1
  视频压制、Av1an 目标画质自动编码（VMAF / SSIMULACRA2 / Butteraugli）、FFVship GPU 质检、
  杜比 Atmos / FLAC / Opus 音频转码、蓝光与 MKV 解复用、一键工具链引导，以及应用内一键安装的伴侣
  VSScope（Rust + Vulkan 1.3 HDR 预览、GPU A/B 对比、36 帧自动诊断、Scening 与 slow.pics 导出）。
Tags:
- av1
- av1an
- bdrip
- ffmpeg
- hdr
- ssimulacra2
- svt-av1
- vapoursynth
- vmaf
- vsscope
- x264
- x265
- 视频压制
- 蓝光解复用
- 音频转码
ReleaseNotesUrl: $releaseNotesUrl
ManifestType: locale
ManifestVersion: $schemaVersion
"@

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText((Join-Path $OutputRoot "$packageIdentifier.yaml"), ($versionManifest -replace "`r`n", "`n") + "`n", $utf8NoBom)
[System.IO.File]::WriteAllText((Join-Path $OutputRoot "$packageIdentifier.installer.yaml"), ($installerManifest -replace "`r`n", "`n") + "`n", $utf8NoBom)
[System.IO.File]::WriteAllText((Join-Path $OutputRoot "$packageIdentifier.locale.en-US.yaml"), ($enLocaleManifest -replace "`r`n", "`n") + "`n", $utf8NoBom)
[System.IO.File]::WriteAllText((Join-Path $OutputRoot "$packageIdentifier.locale.zh-CN.yaml"), ($zhLocaleManifest -replace "`r`n", "`n") + "`n", $utf8NoBom)

Write-Host "Generated Winget manifests for $packageIdentifier $Version in:"
Write-Host "  $OutputRoot"
