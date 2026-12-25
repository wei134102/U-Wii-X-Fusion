# Scan and dialog smoke test

Run from a Visual Studio Developer PowerShell with .NET Framework 4.8 targeting pack, using a fresh output directory (not the release directory):

```powershell
$targets = (Resolve-Path tests/ScanSmokeTest.targets).Path
msbuild "U-Wii-X Fusion.csproj" /t:Build /p:Configuration=Release /p:Platform=x86 /p:OutputPath=bin\scan-smoke\ /p:IntermediateOutputPath=obj\scan-smoke\ "/p:CustomAfterMicrosoftCommonTargets=$targets"
python tests/create_scan_fixtures.py bin/scan-smoke
& "bin/scan-smoke/U-Wii-X Fusion.exe"
```

The test uses the actual WPF MainWindow with a special test entry point, original synthetic fixture files and auto update disabled. It does not access or modify real ROMs. Never distribute the executable built with the test targets as the normal release. Expected: 15 PASS lines and ALL TESTS PASSED.

## UI layout test

Use `tests/UiLayoutSmokeTest.targets` instead, with a fresh output directory and the same fixture generator. The suite includes all 15 scan checks, three platforms at two window sizes, six themes, source selection, advanced filters, pinned save and English header layout. PNG screenshots are written into the test output `screenshots` directory.

## Compact-window and Emulation Wii tests

The UI layout test now checks all dialogs against a 1092x570 logical work area, compact scroll viewports, footer visibility and the independent Emulation Wii main-window entry, with a synthetic catalog and GX texture. Expected: 101 PASS lines.

Run the separate adapter fixture on Windows with .NET Framework 4.8:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-EmulationWiiAdapter.ps1
```

Expected: ALL 23 CHECKS PASSED. Uses synthetic files under obj; no actual SD write, no real ROM contents. The checks include byte order, round-trip, aspect-preserving conversion, duplicate variants, exact full-relative cover paths, backup and no-overwrite behavior.


## Release packaging and publication guards

The release workflow uses package-release.ps1 to check source/EXE version equality and an explicit 21-file manifest, then verifies the ZIP entries and writes SHA-256. Test-PublishRelease.ps1 mocks GitHub API and CLI locally, covering a new release, an existing version, a downgrade, a tag at the wrong commit and a bad checksum. Run each case in a separate pwsh process from the repository root; no live network calls are made by these fixtures.
