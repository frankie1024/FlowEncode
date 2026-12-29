param(
    [switch]$Check
)

$ErrorActionPreference = "Stop"

. (Join-Path $PSScriptRoot "repo-build-common.ps1")

function Get-UpdatedReadmeBadgeContent {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Content,
        [Parameter(Mandatory = $true)]
        [string]$Version
    )

    return [System.Text.RegularExpressions.Regex]::Replace(
        $Content,
        'https://img\.shields\.io/badge/version-[^"\s)]+-167a7f',
        "https://img.shields.io/badge/version-$Version-167a7f")
}

function Get-UpdatedXmlAttributeContent {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Content,
        [Parameter(Mandatory = $true)]
        [string]$Pattern,
        [Parameter(Mandatory = $true)]
        [string]$Replacement
    )

    return [System.Text.RegularExpressions.Regex]::Replace(
        $Content,
        $Pattern,
        { param($match) $match.Groups[1].Value + $Replacement + $match.Groups[2].Value },
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
}

function Sync-TrackedFile {
    param(
        [Parameter(Mandatory = $true)]
        [string]$Path,
        [Parameter(Mandatory = $true)]
        [string]$UpdatedContent,
        [Parameter(Mandatory = $true)]
        [string]$MismatchMessage,
        [switch]$CheckOnly
    )

    $content = Get-Content -Path $Path -Raw -Encoding utf8
    if ([string]::Equals($content, $UpdatedContent, [System.StringComparison]::Ordinal)) {
        return $false
    }

    if ($CheckOnly) {
        $script:mismatches.Add($MismatchMessage)
        return $false
    }

    $rawBytes = [System.IO.File]::ReadAllBytes($Path)
    $hasBom = $rawBytes.Length -ge 3 -and $rawBytes[0] -eq 0xEF -and $rawBytes[1] -eq 0xBB -and $rawBytes[2] -eq 0xBF
    $encoding = New-Object System.Text.UTF8Encoding($hasBom)
    [System.IO.File]::WriteAllText($Path, $UpdatedContent, $encoding)
    $script:changedFiles.Add($Path)
    return $true
}

$repoRoot = Get-RepositoryRoot
$versionInfo = Get-FlowEncodeVersionInfo
$packageManifestPath = Join-Path $repoRoot "FlowEncode\Package.appxmanifest"
$applicationManifestPath = Join-Path $repoRoot "FlowEncode\app.manifest"
$readmePaths = @(
    (Join-Path $repoRoot "README.md"),
    (Join-Path $repoRoot "README.en.md")
)
$docsHtmlPaths = @(
    (Join-Path $repoRoot "docs\index.html"),
    (Join-Path $repoRoot "docs\en\index.html")
)

$changedFiles = New-Object System.Collections.Generic.List[string]
$mismatches = New-Object System.Collections.Generic.List[string]

$packageManifestContent = Get-Content -Path $packageManifestPath -Raw -Encoding utf8
$updatedPackageManifestContent = Get-UpdatedXmlAttributeContent `
    -Content $packageManifestContent `
    -Pattern '(<Identity\b[^>]*\bVersion=")[^"]+(")' `
    -Replacement $versionInfo.VersionInfo
Sync-TrackedFile `
    -Path $packageManifestPath `
    -UpdatedContent $updatedPackageManifestContent `
    -MismatchMessage "Version metadata is out of sync: $packageManifestPath" `
    -CheckOnly:$Check | Out-Null

$applicationManifestContent = Get-Content -Path $applicationManifestPath -Raw -Encoding utf8
$updatedApplicationManifestContent = Get-UpdatedXmlAttributeContent `
    -Content $applicationManifestContent `
    -Pattern '(<assemblyIdentity\b[^>]*\bversion=")[^"]+(")' `
    -Replacement $versionInfo.VersionInfo
Sync-TrackedFile `
    -Path $applicationManifestPath `
    -UpdatedContent $updatedApplicationManifestContent `
    -MismatchMessage "Version metadata is out of sync: $applicationManifestPath" `
    -CheckOnly:$Check | Out-Null

foreach ($readmePath in $readmePaths) {
    $readmeContent = Get-Content -Path $readmePath -Raw -Encoding utf8
    $updatedReadmeContent = Get-UpdatedReadmeBadgeContent -Content $readmeContent -Version $versionInfo.Version
    Sync-TrackedFile `
        -Path $readmePath `
        -UpdatedContent $updatedReadmeContent `
        -MismatchMessage "Version badge is out of sync: $readmePath" `
        -CheckOnly:$Check | Out-Null
}

foreach ($docsHtmlPath in $docsHtmlPaths) {
    $docsHtmlContent = Get-Content -Path $docsHtmlPath -Raw -Encoding utf8
    $softwareVersionPattern = '("softwareVersion"\s*:\s*")[^"]+(")'
    if (-not [System.Text.RegularExpressions.Regex]::IsMatch($docsHtmlContent, $softwareVersionPattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
        if ($Check) {
            $mismatches.Add("JSON-LD softwareVersion field is missing: $docsHtmlPath")
            continue
        }

        throw "JSON-LD softwareVersion field is missing: $docsHtmlPath"
    }

    $updatedDocsHtmlContent = Get-UpdatedXmlAttributeContent `
        -Content $docsHtmlContent `
        -Pattern $softwareVersionPattern `
        -Replacement $versionInfo.Version
    Sync-TrackedFile `
        -Path $docsHtmlPath `
        -UpdatedContent $updatedDocsHtmlContent `
        -MismatchMessage "JSON-LD softwareVersion is out of sync: $docsHtmlPath" `
        -CheckOnly:$Check | Out-Null
}

if ($Check -and $mismatches.Count -eq 0) {
    Write-Host "Version metadata is synchronized."
}
elseif ($Check) {
    throw ("Version metadata is out of sync:`n - " + ($mismatches -join "`n - "))
}
elseif (-not $Check -and $changedFiles.Count -eq 0) {
    Write-Host "No version metadata updates were required."
}
elseif (-not $Check) {
    Write-Host "Updated version metadata:"
    foreach ($file in $changedFiles) {
        Write-Host " - $file"
    }
}
