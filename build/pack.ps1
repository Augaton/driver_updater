#Requires -Version 7
# Packs the published app for the installer: its files joined in a zip that does not compress, then
# the whole compressed by Windows (LZMS), so that what the files share is only stored once. The
# installer unpacks it with the same code. Called by the CI pipeline.
param([Parameter(Mandatory)][string] $Folder, [Parameter(Mandatory)][string] $Output)
$ErrorActionPreference = 'Stop'

Add-Type -Path "$PSScriptRoot/../src/DriverUpdater.Setup/Engine/Lzms.cs"
Add-Type -AssemblyName System.IO.Compression.FileSystem

$zip = Join-Path ([IO.Path]::GetTempPath()) "$([guid]::NewGuid()).zip"
try {
    [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $Folder).Path, $zip, [IO.Compression.CompressionLevel]::NoCompression, $false)
    $files = [IO.File]::ReadAllBytes($zip)
}
finally {
    Remove-Item $zip -Force -ErrorAction SilentlyContinue
}
$packed = [DriverUpdater.Setup.Lzms]::Compress($files)
[IO.File]::WriteAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output), $packed)
'{0:N1} Mo, {1:N1} Mo une fois compressés.' -f ($files.Length / 1MB), ($packed.Length / 1MB)
