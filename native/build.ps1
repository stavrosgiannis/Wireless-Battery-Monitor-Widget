<#
.SYNOPSIS
Builds the helper program that reads the devices (native/device-reader with BatteryHub's drivers).

.DESCRIPTION
The result is native/out/win-<arch>/WirelessBatteryMonitor.Devices-p<protocol>-<version>.exe. The app's build takes it
from there. Needs Rust (https://rustup.rs), the MSVC build tools and the submodule (git submodule update --init).

.EXAMPLE
./native/build.ps1              # for this PC
./native/build.ps1 -Arch arm64
./native/build.ps1 -Test        # with format check, lints and unit tests
./native/build.ps1 -BatteryHub main   # with BatteryHub's newest commit instead of the one the submodule points to
#>
param(
    [ValidateSet('x64', 'arm64')]
    [string] $Arch = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant(),
    [string] $BatteryHub, # a commit or branch of BatteryHub; empty: what is checked out in external/BatteryHub
    [switch] $Test
)

$ErrorActionPreference = 'Stop'
$target = @{ x64 = 'x86_64-pc-windows-msvc'; arm64 = 'aarch64-pc-windows-msvc' }[$Arch]
$out = Join-Path $PSScriptRoot "out/win-$Arch"

function Invoke-Checked([string] $Program, [string[]] $Arguments) {
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program $Arguments failed ($LASTEXITCODE)" }
}

if (-not (Test-Path (Join-Path $PSScriptRoot '../external/BatteryHub/Cargo.toml'))) {
    throw 'external/BatteryHub is empty: run "git submodule update --init" first.'
}

if ($BatteryHub) {
    $drivers = Join-Path $PSScriptRoot '../external/BatteryHub'
    Invoke-Checked git @('-C', $drivers, 'fetch', '--quiet', 'origin', $BatteryHub)
    Invoke-Checked git @('-C', $drivers, 'checkout', '--quiet', '--detach', 'FETCH_HEAD')
}

# From the crate's folder: its rust-toolchain.toml and .cargo/config.toml apply only there.
Push-Location (Join-Path $PSScriptRoot 'device-reader')
try {
    Invoke-Checked rustup @('toolchain', 'install')

    if ($Test) {
        Invoke-Checked cargo @('fmt', '--check')
        Invoke-Checked cargo @('clippy', '--release', '--target', $target, '--', '-D', 'warnings')
        Invoke-Checked cargo @('test')
    }

    # Not --locked: a new BatteryHub commit may bring a new version number or dependency, and Dependabot, which
    # moves the submodule, does not touch Cargo.lock. What the lock file has stays as it is.
    # JSON messages (one per line) on stdout, compiler output on stderr.
    $messages = Invoke-Checked cargo @('build', '--release', '--target', $target, '--message-format', 'json-render-diagnostics') |
        ForEach-Object { $_ | ConvertFrom-Json }
    $exe = ($messages | Where-Object { $_.reason -eq 'compiler-artifact' -and $_.target.name -eq 'device-reader' -and $_.executable }).executable
    $version = ($messages | Where-Object reason -eq 'build-script-executed' | ForEach-Object { $_.env } |
        Where-Object { $_[0] -eq 'DEVICES_VERSION' } | ForEach-Object { $_[1] })
    $protocol = [regex]::Match((Get-Content src/reply.rs -Raw), 'PROTOCOL: u32 = (\d+);').Groups[1].Value
    if (-not $exe -or -not $version -or -not $protocol) { throw "Unexpected cargo output: exe '$exe', version '$version', protocol '$protocol'" }
}
finally { Pop-Location }

# Only one program per architecture: an older one would go into the app as well.
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null
$program = Join-Path $out "WirelessBatteryMonitor.Devices-p$protocol-$version.exe"
Copy-Item $exe $program
Get-Item $program | Format-Table Name, Length
