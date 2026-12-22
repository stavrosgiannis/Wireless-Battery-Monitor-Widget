# Packs a setup into the two files that the updater of version 1 downloads (see README.md):
#   WirelessBatteryMonitor-<version>-win-<arch>.zip
#   WirelessBatteryMonitor-<version>-win-<arch>.msix   (only with -Pfx, as an unsigned one is of no use)
param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [ValidateSet('x64', 'arm64')] [string] $Arch,
    [Parameter(Mandatory)] [string] $OutDir,
    [string] $Pfx,
    [string] $PfxPassword,
    [string] $TimestampUrl
)
$ErrorActionPreference = 'Stop'

# The updater only takes a package with an exe of the running app's name at its top.
$exeName = 'Wireless Battery Monitor Widget.exe'
$name = "WirelessBatteryMonitor-$Version-win-$Arch"
$OutDir = (New-Item -ItemType Directory -Force $OutDir).FullName
$work = Join-Path ([IO.Path]::GetTempPath()) "wbm-version1-$([guid]::NewGuid())"
New-Item -ItemType Directory $work | Out-Null
try {
    Copy-Item $Setup (Join-Path $work $exeName)
    Copy-Item (Join-Path $PSScriptRoot '..\..\LICENSE') (Join-Path $work 'LICENSE.txt')

    if (-not $Pfx) {
        Compress-Archive -Path "$work\*" -DestinationPath "$OutDir\$name.zip" -Force
        return
    }

    Copy-Item (Join-Path $PSScriptRoot 'Assets') $work -Recurse
    $manifest = [xml](Get-Content (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw)
    $manifest.Package.Identity.Version = "$Version.0"
    $manifest.Package.Identity.ProcessorArchitecture = $Arch
    $manifest.Save((Join-Path $work 'AppxManifest.xml'))

    $sdk = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe' | Sort-Object FullName | Select-Object -Last 1
    if (-not $sdk) { throw 'makeappx.exe not found (Windows SDK)' }
    & $sdk.FullName pack /o /h SHA256 /d $work /p "$OutDir\$name.msix" | Out-Host
    if ($LASTEXITCODE) { throw "makeappx failed ($LASTEXITCODE)" }

    # With a timestamp the signature stays valid after the certificate has expired.
    $timestamp = if ($TimestampUrl) { '/tr', $TimestampUrl, '/td', 'SHA256' } else { @() }
    & (Join-Path $sdk.DirectoryName 'signtool.exe') sign /fd SHA256 @timestamp /f $Pfx /p $PfxPassword "$OutDir\$name.msix" | Out-Host
    if ($LASTEXITCODE) { throw "signtool failed ($LASTEXITCODE)" }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
