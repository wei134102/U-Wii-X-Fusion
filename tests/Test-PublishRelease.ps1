param([ValidateSet('new','duplicate','older','wrongtag','badchecksum')][string]$Case)
$ErrorActionPreference='Stop'
$repo=(Get-Location).Path
$script=Join-Path $repo '.github\scripts\publish-release.ps1'
$work=Join-Path $repo ('obj\publish-test-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $work 'release-output') -Force | Out-Null
Set-Location -LiteralPath $work
$env:RELEASE_VERSION='1.0.0.17';$env:GITHUB_REPOSITORY='owner/test';$env:GITHUB_SHA=('a'*40);$env:GITHUB_REF='refs/heads/main';$env:GH_TOKEN='fixture-not-a-token'
$zip='release-output/U-Wii-X-Fusion-1.0.0.17.zip'
[IO.File]::WriteAllText((Join-Path $work $zip),'fixture-not-a-release')
$hash=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
if($Case -eq 'badchecksum'){$hash='0'*64}
"$hash  U-Wii-X-Fusion-1.0.0.17.zip" | Set-Content -LiteralPath "$zip.sha256"
$global:wasPublished=$false
function global:Invoke-RestMethod {
 param($Uri,$Headers)
 if($Uri -match '/releases/tags/') {
    if($global:wasPublished){return [pscustomobject]@{draft=$false;prerelease=$false;html_url='fixture://release';assets=@([pscustomobject]@{name='U-Wii-X-Fusion-1.0.0.17.zip';size=(Get-Item -LiteralPath $zip).Length},[pscustomobject]@{name='U-Wii-X-Fusion-1.0.0.17.zip.sha256'})}}
    if($Case -eq 'duplicate'){return [pscustomobject]@{draft=$false}}
    return $null
 }
 if($Uri -match '/releases/latest$'){return [pscustomobject]@{tag_name=$(if($Case -eq 'older'){'v1.0.0.18'}else{'v1.0.0.14'})}}
 if($Uri -match '/git/ref/tags/') {if($Case -eq 'wrongtag'){return @{ref='fixture'}};return $null}
 if($Uri -match '/commits/') {return @{sha=('b'*40)}}
 throw "Unexpected mock request $Uri"
}
function global:gh {
 if($Case -ne 'new'){throw "Should not publish: $Case"}
 if($args -notcontains $env:GITHUB_SHA -or $args -notcontains 'v1.0.0.17' -or $args -notcontains '--latest'){throw 'Wrong release args'}
 $global:wasPublished=$true
 $global:LASTEXITCODE=0
}
try {
 & $script
 if($Case -eq 'new' -and !$global:wasPublished){throw 'Missing mock publication'}
 if($Case -in @('wrongtag','badchecksum')){throw 'Unexpected acceptance'}
 Write-Host "PASS: $Case"
} catch {
 if(($Case -eq 'wrongtag' -and $_.Exception.Message -match 'different commit') -or ($Case -eq 'badchecksum' -and $_.Exception.Message -match 'checksum mismatch')){Write-Host "PASS: $Case";exit 0}
 throw
}
