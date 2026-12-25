param(
    [string]$BuildDir = 'bin\x86\Release',
    [string]$OutputDir = 'release-output'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Set-Location -LiteralPath $root
$build = (Resolve-Path -LiteralPath $BuildDir).Path
$assembly = Get-Content -LiteralPath 'Properties\AssemblyInfo.cs' -Raw
$assemblyVersion = [regex]::Matches($assembly, '\[assembly:\s*AssemblyVersion\("([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)"\)\]')
$fileVersion = [regex]::Matches($assembly, '\[assembly:\s*AssemblyFileVersion\("([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)"\)\]')
if ($assemblyVersion.Count -ne 1 -or $fileVersion.Count -ne 1 -or $assemblyVersion[0].Groups[1].Value -ne $fileVersion[0].Groups[1].Value) {
    throw 'AssemblyVersion and AssemblyFileVersion must be identical four-part versions.'
}
$version = $assemblyVersion[0].Groups[1].Value
$exe = Join-Path $build 'U-Wii-X Fusion.exe'
if ([Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString() -cne $version -or
    (Get-Item -LiteralPath $exe).VersionInfo.FileVersion -cne $version) {
    throw "Built EXE does not match source version $version"
}

# Explicit release manifest; never publish local settings, caches, ROMs or debug files.
$required = @(
    'U-Wii-X Fusion.exe',
    'U-Wii-X Fusion.exe.config',
    'Patcher.exe',
    'EntityFramework.dll',
    'EntityFramework.SqlServer.dll',
    'System.Data.SQLite.dll',
    'System.Data.SQLite.EF6.dll',
    'System.Data.SQLite.Linq.dll',
    'System.Net.FtpClient.dll',
    'x86\SQLite.Interop.dll',
    'x64\SQLite.Interop.dll',
    'zh-CN\U-Wii-X Fusion.resources.dll',
    'icons\icon.ico',
    'icons\icon.png',
    'Data\wiitdb.xml',
    'Data\gametitle.txt',
    'Data\wiiutdb.xml',
    'Data\gametitle_wiiu.txt',
    'Data\wiiu_games.json',
    'Data\wiiu_titles.json',
    'Data\xbox360_titles.json'
)
foreach ($relative in $required) {
    $file = Join-Path $build $relative
    if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -eq 0) {
        throw "Missing or empty release dependency: $relative"
    }
}
$out = (New-Item -ItemType Directory -Force -Path $OutputDir).FullName
$stage = (New-Item -ItemType Directory -Path (Join-Path $out ('package-' + [guid]::NewGuid().ToString('N')))).FullName
foreach ($relative in $required) {
    $dest = Join-Path $stage $relative
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
    Copy-Item -LiteralPath (Join-Path $build $relative) -Destination $dest
}
$zipName = "U-Wii-X-Fusion-$version.zip"
$zip = Join-Path $out $zipName
if (Test-Path -LiteralPath $zip) { throw "Package already exists: $zip. Use an empty output directory." }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $actual = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
    $expected = @($required | ForEach-Object { $_.Replace('\','/') })
    if (@(Compare-Object ($expected | Sort-Object) ($actual | Sort-Object)).Count -ne 0) {
        throw 'ZIP contents do not match the release manifest.'
    }
} finally {
    $archive.Dispose()
}
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $zipName" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
if ($env:GITHUB_OUTPUT) { "version=$version" | Out-File -FilePath $env:GITHUB_OUTPUT -Append -Encoding utf8 }
Write-Host "Verified v$version package: $zip ($($required.Count) files, SHA256 $hash)"
