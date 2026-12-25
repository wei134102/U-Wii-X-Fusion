$ErrorActionPreference = 'Stop'
$version = $env:RELEASE_VERSION
$repo = $env:GITHUB_REPOSITORY
$sha = $env:GITHUB_SHA
if ($version -notmatch '^\d+\.\d+\.\d+\.\d+$' -or $sha -notmatch '^[0-9a-f]{40}$' -or $repo -notmatch '^[\w.-]+/[\w.-]+$') {
    throw 'Invalid release version, repository or source commit.'
}
if ($env:GITHUB_REF -ne 'refs/heads/main') { throw 'Only main can publish a stable release.' }
if (!$env:GH_TOKEN) { throw 'Missing GitHub token.' }
$tag = "v$version"
$zip = "release-output/U-Wii-X-Fusion-$version.zip"
$checksum = "$zip.sha256"
$actualHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$expectedHash = ((Get-Content -LiteralPath $checksum -Raw).Trim() -split '\s+')[0].ToLowerInvariant()
if ($actualHash -cne $expectedHash) { throw 'Downloaded artifact checksum mismatch.' }

$headers = @{
    Authorization = "Bearer $env:GH_TOKEN"
    Accept = 'application/vnd.github+json'
    'User-Agent' = 'Fusion-Automated-Release'
}
function Get-GitHubOrNull([string]$path) {
    try {
        Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/$path" -Headers $headers
    } catch {
        if ($_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { return $null }
        throw
    }
}

# Successful releases are immutable by this workflow. A rerun never replaces an asset.
$existing = Get-GitHubOrNull "releases/tags/$tag"
if ($existing) {
    if ($existing.draft) { throw "Draft $tag already exists. Review the failed draft before rerunning." }
    Write-Host "$tag already published; no replacement."
    exit 0
}
$latest = Get-GitHubOrNull 'releases/latest'
if ($latest) {
    $latestVersion = $latest.tag_name -replace '^[vV]', ''
    if ($latestVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw "Unrecognized latest tag: $($latest.tag_name)" }
    if ($latestVersion.Split('.').Count -eq 3) { $latestVersion += '.0' }
    if (([version]$version) -le ([version]$latestVersion)) {
        Write-Host "Source version $version is not newer than $latestVersion; build artifact retained, release skipped."
        exit 0
    }
}

# If the user already made a tag, require it to reference the exact tested commit.
$ref = Get-GitHubOrNull "git/ref/tags/$tag"
$tagArgs = @('--target', $sha)
if ($ref) {
    $commit = Get-GitHubOrNull "commits/$tag"
    if (!$commit -or $commit.sha -cne $sha) { throw "Existing tag $tag points to a different commit." }
    $tagArgs = @('--verify-tag')
}
gh release create $tag $zip $checksum --repo $repo @tagArgs --title "Release $tag" --generate-notes --latest
if ($LASTEXITCODE -ne 0) { throw "GitHub release creation failed for $tag" }
$published = Get-GitHubOrNull "releases/tags/$tag"
if (!$published -or $published.draft -or $published.prerelease -or
    @($published.assets | Where-Object { $_.name -eq (Split-Path -Leaf $zip) -and $_.size -eq (Get-Item -LiteralPath $zip).Length }).Count -ne 1 -or
    @($published.assets | Where-Object { $_.name -eq (Split-Path -Leaf $checksum) }).Count -ne 1) {
    throw 'Release is not published with both expected assets.'
}
Write-Host "Published $($published.html_url)"
