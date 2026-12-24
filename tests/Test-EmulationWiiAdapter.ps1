$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Drawing,WindowsBase,PresentationCore
$refs=@('System.dll','System.Core.dll','System.Drawing.dll',[System.Windows.Media.Imaging.BitmapSource].Assembly.Location,[System.Windows.Threading.Dispatcher].Assembly.Location)
Add-Type -Path @('Core\EmulationWii\Library.cs','tests\EmulationWiiAdapterSmokeTest.cs') -ReferencedAssemblies $refs
$work=Join-Path (Get-Location) ('obj\emulation-adapter-test-'+[guid]::NewGuid().ToString('N'))
[EmulationWiiAdapterSmokeTest]::Run($work)
Write-Host "Fixture: $work"
