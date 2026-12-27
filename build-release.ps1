# Builds Wireless Battery Monitor and writes the release files (the files users download) to release\:
#   release\WirelessBatteryMonitor-Setup-v2.0.0.exe        (x64)
#   release\WirelessBatteryMonitor-Setup-v2.0.0-arm64.exe  (Windows on ARM)
#   release\WirelessBatteryMonitor-<name>-Addon-x64.dll, -aarch64.dll  (the official add-ons, addons\)
#   release\SHA256SUMS.txt
#   release\WirelessBatteryMonitor-2.0.0-win-x64.zip, -win-arm64.zip  (the setup again, for the updater of
#                                                          version 1, see installer\version1\README.md)
# The version comes from the environment variable WBM_VERSION (the release workflow takes it from the
# git tag); without it the build is 0.0.0. The updater needs these file names (src\update.rs).
# cargo prints progress on stderr, so failures are detected through exit codes.
#
# -Arch x64 or -Arch arm64 builds only that one (the Build workflow does both at the same time).
param([ValidateSet('x64', 'arm64')] [string[]] $Arch = @('x64', 'arm64'))
Set-Location $PSScriptRoot

# MSVC link.exe fails (LNK1104) when the build path gets close to MAX_PATH; build elsewhere then.
if (-not $env:CARGO_TARGET_DIR -and $PSScriptRoot.Length -gt 100) {
    $env:CARGO_TARGET_DIR = Join-Path $env:TEMP 'wireless-battery-monitor-target'
}

# Two setups, each with its own program embedded: x64 (WirelessBatteryMonitor-Setup-vX.exe) and ARM64
# (WirelessBatteryMonitor-Setup-vX-arm64.exe, built natively for ARM64). ARM64 needs:
# rustup target add aarch64-pc-windows-msvc, and the Visual Studio component
# "MSVC ... ARM64/ARM64EC build tools".
$triples = @{ x64 = 'x86_64-pc-windows-msvc'; arm64 = 'aarch64-pc-windows-msvc' }
$suffix = @{ x64 = ''; arm64 = '-arm64' }
$setups = @{}
# The official add-ons are built first: the program is built knowing their checksums, so an add-on
# installed from a file can be checked to be the real one. It downloads them from the release it came
# with (src\addons.rs), so they need these names.
$addonArch = @{ x64 = 'x64'; arm64 = 'aarch64' }
$addons = [ordered]@{ components = 'Components'; music = 'Music'; microphone = 'Microphone'; ping = 'Ping' }
foreach ($a in $Arch) {
    $triple = $triples[$a]
    foreach ($addon in $addons.Keys) {
        cargo build --release --locked --manifest-path "addons\$addon\Cargo.toml" --target $triple --target-dir target\addons
        if ($LASTEXITCODE) { throw "add-on build failed ($addon, $triple)" }
        Set-Item "env:BH_ADDON_SHA_$($addon.ToUpper())" (Get-FileHash "target\addons\$triple\release\batteryhub_addon_$addon.dll" -Algorithm SHA256).Hash.ToLower()
    }
    cargo build --release --locked --bin wireless-battery-monitor --target $triple
    if ($LASTEXITCODE) { throw "cargo build failed ($triple)" }
    $target = (cargo metadata --format-version 1 --no-deps | ConvertFrom-Json).target_directory
    $env:BH_PAYLOAD_DIR = Join-Path $target "$triple\release"
    cargo build --release --locked --manifest-path installer\Cargo.toml --target $triple
    if ($LASTEXITCODE) { throw "setup build failed ($triple)" }
    # The setup is its own cargo project, so it may build into a different target directory.
    $setupTarget = (cargo metadata --format-version 1 --no-deps --manifest-path installer\Cargo.toml | ConvertFrom-Json).target_directory
    $setups[$a] = Join-Path $setupTarget "$triple\release\WirelessBatteryMonitor-Setup.exe"
    # A PC without the Visual C++ Redistributable could not start it.
    if ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($setups[$a])) -match 'VCRUNTIME140') { throw "the setup needs VCRUNTIME140.dll ($triple)" }
}

$version = if ($env:WBM_VERSION) { $env:WBM_VERSION.Trim() } else { '0.0.0' }
Remove-Item release -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory release | Out-Null
foreach ($a in $Arch) {
    Copy-Item $setups[$a] "release\WirelessBatteryMonitor-Setup-v$version$($suffix[$a]).exe"
    foreach ($addon in $addons.Keys) {
        Copy-Item "target\addons\$($triples[$a])\release\batteryhub_addon_$addon.dll" "release\WirelessBatteryMonitor-$($addons[$addon])-Addon-$($addonArch[$a]).dll"
    }
}
$sums = Get-ChildItem release\*.exe, release\*.dll | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name }
# Unix line ends, for sha256sum -c in the release workflow.
[IO.File]::WriteAllText((Join-Path $PWD 'release\SHA256SUMS.txt'), (($sums -join "`n") + "`n"))

foreach ($a in $Arch) {
    # Version 1 only takes a ZIP with an exe of its own name at the top.
    $folder = New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) "wbm-version1-$([guid]::NewGuid())")
    Copy-Item $setups[$a] (Join-Path $folder 'Wireless Battery Monitor Widget.exe')
    Copy-Item LICENSE (Join-Path $folder 'LICENSE.txt')
    Compress-Archive "$folder\*" "release\WirelessBatteryMonitor-$version-win-$a.zip"
    Remove-Item $folder -Recurse -Force
}

# With a release-signing key (scripts\new-signing-key.ps1), SHA256SUMS.txt is signed: programs
# built with release-signing.pub refuse updates whose checksums are not signed with this key.
if (Test-Path release-signing.pub) {
    Add-Type -AssemblyName System.Core
    $key = [System.Security.Cryptography.CngKey]::Open('BatteryHub Release Signing')
    $ecdsa = New-Object System.Security.Cryptography.ECDsaCng $key
    $ecdsa.HashAlgorithm = [System.Security.Cryptography.CngAlgorithm]::Sha256
    $sums = [IO.File]::ReadAllBytes((Resolve-Path release\SHA256SUMS.txt))
    $sig = $ecdsa.SignData($sums)
    if (-not $ecdsa.VerifyData($sums, $sig)) { throw 'signature check failed' }
    $hex = -join ($sig | ForEach-Object { $_.ToString('x2') })
    [IO.File]::WriteAllText((Join-Path $PWD 'release\SHA256SUMS.txt.sig'), $hex + "`n")
    'Signed SHA256SUMS.txt -> SHA256SUMS.txt.sig'
} else {
    'Not signed (no release-signing.pub; see scripts\new-signing-key.ps1)'
}
Get-ChildItem release | ForEach-Object { '{0,-50} {1,8:N0} KB' -f $_.Name, ($_.Length / 1KB) }
