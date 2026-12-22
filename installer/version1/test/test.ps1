# Updates a real version 1.2.5 to the setups in a release folder, with version 1's own updater code
# (Program.cs), as the portable app and as the MSIX. For the build machine only: it installs and removes
# programs of the current user and trusts a throwaway certificate.
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $ReleaseDir = (Join-Path $PSScriptRoot '..\..\..\release')
)
$ErrorActionPreference = 'Stop'
if (-not $env:GITHUB_ACTIONS) { throw 'Only for GitHub Actions: this changes the installed programs of the user.' }

$old = '1.2.5'
$repo = 'https://github.com/stavrosgiannis/Wireless-Battery-Monitor-Widget'
$oldExe = 'Wireless Battery Monitor Widget.exe'
$ReleaseDir = (Resolve-Path $ReleaseDir).Path
$work = Join-Path $env:RUNNER_TEMP 'version1-test'
New-Item -ItemType Directory -Force $work | Out-Null

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\WirelessBatteryMonitor\Taskbar'
$newExe = Join-Path $installDir 'wireless-battery-monitor.exe'
$setupLog = Join-Path ([IO.Path]::GetTempPath()) 'WirelessBatteryMonitor-Setup.log'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Check([bool] $ok, [string] $what) {
    if ($ok) { Write-Host "  ok    $what"; return }
    Write-Host "::error::Update from version 1: $what"
    Write-Host '--- setup log'; Get-Content $setupLog -ErrorAction SilentlyContinue | Out-Host
    Write-Host '--- processes'; Get-Process *batter* -ErrorAction SilentlyContinue | Format-Table Id, Path | Out-Host
    throw "Failed: $what"
}
function Wait([scriptblock] $done, [int] $seconds = 90) {
    $end = (Get-Date).AddSeconds($seconds)
    while (-not (& $done)) { if ((Get-Date) -gt $end) { return $false }; Start-Sleep -Milliseconds 500 }
    $true
}
function RunValue([string] $name) { (Get-ItemProperty $run -ErrorAction SilentlyContinue).$name }
function IsRunning([string] $path) { [bool](Get-Process -ErrorAction SilentlyContinue | Where-Object Path -eq $path) }
# The setup's last line, written when everything is done.
function SetupIsDone { (Get-Content $setupLog -ErrorAction SilentlyContinue | Select-Object -Last 1) -match '\bDone$' }

function CheckInstalled {
    Check ((Get-Item $newExe).VersionInfo.ProductVersion -eq $Version) "the new program is installed in version $Version"
    Check (IsRunning $newExe) 'it runs'
    Check ((RunValue 'Wireless Battery Monitor') -eq "`"$newExe`"") 'it starts with Windows, as version 1 did'
    Check ($null -eq (RunValue 'WirelessBatteryMonitor')) 'version 1 no longer starts with Windows'
}
function Uninstall {
    $setup = Start-Process (Join-Path $installDir 'WirelessBatteryMonitor-Setup.exe') '/uninstall', '/S', '/purge' -Wait -PassThru
    Check ($setup.ExitCode -eq 0 -and -not (Test-Path $newExe)) 'the new program can be uninstalled'
    Remove-Item $setupLog -ErrorAction SilentlyContinue
}

# The updater of version 1, built from the sources of its last release.
$sources = Join-Path $work 'sources'
git fetch --quiet --depth 1 origin "refs/tags/v${old}:refs/tags/v$old"
git worktree add --quiet --force $sources "v$old"
$updater = Join-Path $work 'updater'
dotnet build (Join-Path $PSScriptRoot 'OldUpdater.csproj') -c Release -o $updater "-p:Version1Dir=$sources" -v quiet -nologo | Out-Host
if ($LASTEXITCODE) { throw "The updater of version 1 does not build ($LASTEXITCODE)" }
$updater = Join-Path $updater 'OldUpdater.exe'

function UnpackVersion1([string] $dir) {
    $zip = Join-Path $work "$old.zip"
    if (-not (Test-Path $zip)) { Invoke-WebRequest "$repo/releases/download/v$old/WirelessBatteryMonitor-$old-win-x64.zip" -OutFile $zip }
    Expand-Archive $zip $dir
    Set-Content (Join-Path $dir 'my notes.txt') 'mine'
    Set-ItemProperty $run 'WirelessBatteryMonitor' "`"$(Join-Path $dir $oldExe)`""
}

Write-Host "`nPortable: update from $old"
$app = Join-Path $work "WirelessBatteryMonitor-$old-win-x64"
UnpackVersion1 $app
& $updater portable $ReleaseDir $Version $app
Check ($LASTEXITCODE -eq 0) 'version 1 finds, downloads and starts the update'
Check (Wait { SetupIsDone }) 'the update finishes'
CheckInstalled
Check (((Get-ChildItem $app -Force).Name -join ', ') -eq 'my notes.txt') "only the user's own file is left in the folder of version 1"
Uninstall

Write-Host "`nPortable: the new program cannot be installed"
$app = Join-Path $work 'again'
UnpackVersion1 $app
$before = (Get-ChildItem $app -Recurse -File | Get-FileHash).Hash -join ' '
$blocker = Split-Path $installDir
Set-Content $blocker 'a file where the folder should be'
& $updater portable $ReleaseDir $Version $app
Check ($LASTEXITCODE -eq 0) 'version 1 starts the update'
Check (Wait { (Get-Content $setupLog -ErrorAction SilentlyContinue) -match 'Version 1 stays' }) 'the setup gives up'
Start-Sleep 3
Write-Host "  version 1 runs again: $(IsRunning (Join-Path $app $oldExe))"
Get-Process -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $app $oldExe) | Stop-Process -Force
$after = (Get-ChildItem $app -Recurse -File | Where-Object FullName -notmatch '\\\.update\\' | Get-FileHash).Hash -join ' '
Check ($before -eq $after) 'version 1 is unchanged'
Check ((RunValue 'WirelessBatteryMonitor') -like "*$oldExe*") 'and still starts with Windows'
Remove-Item $blocker
Remove-ItemProperty $run 'WirelessBatteryMonitor'
Remove-Item $setupLog

Write-Host "`nMSIX: update from $old"
# Signed with a throwaway certificate of the same publisher; a release is signed with the real one.
$certificate = New-SelfSignedCertificate -Type Custom -Subject 'CN=stavrosgiannis' -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My `
    -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}'
$password = [guid]::NewGuid().ToString()
$pfx = Join-Path $work 'throwaway.pfx'
Export-PfxCertificate $certificate -FilePath $pfx -Password (ConvertTo-SecureString $password -AsPlainText -Force) | Out-Null
$public = Join-Path $work 'throwaway.cer'
Export-Certificate $certificate -FilePath $public | Out-Null
$oldPublic = Join-Path $work 'WirelessBatteryMonitor.cer'
Invoke-WebRequest "$repo/releases/download/v$old/WirelessBatteryMonitor.cer" -OutFile $oldPublic
$public, $oldPublic | ForEach-Object { Import-Certificate $_ -CertStoreLocation Cert:\LocalMachine\TrustedPeople | Out-Null }

$msixDir = Join-Path $work 'msix'
& (Join-Path $PSScriptRoot '..\pack.ps1') -Setup (Join-Path $ReleaseDir "WirelessBatteryMonitor-Setup-v$Version.exe") `
    -Version $Version -Arch x64 -OutDir $msixDir -Pfx $pfx -PfxPassword $password

$oldMsix = Join-Path $work "$old.msix"
Invoke-WebRequest "$repo/releases/download/v$old/WirelessBatteryMonitor-$old-win-x64.msix" -OutFile $oldMsix
Add-AppxPackage $oldMsix
$package = Get-AppxPackage '9f8676b6-fd41-4633-9c94-56dc765f905b'
Check ($package.Version -eq "$old.0") "version $old is installed"

$download = & $updater msix $msixDir $Version
Check ($LASTEXITCODE -eq 0) 'version 1 finds and downloads the update'
# What App Installer does with the file: update the package, then start it.
Add-AppxPackage $download -ForceApplicationShutdown
$package = Get-AppxPackage $package.Name
Check ($package.Version -eq "$Version.0") 'Windows takes the new package as an update'
Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!App"
Check (Wait { SetupIsDone }) 'the update finishes'
Check ((Get-Item $newExe).VersionInfo.ProductVersion -eq $Version) "the new program is installed in version $Version"
Check ($null -eq (Get-AppxPackage $package.Name)) 'the package of version 1 is gone'
Check (IsRunning $newExe) 'the new program runs'
Get-Content $setupLog | Out-Host
Uninstall

git worktree remove --force $sources
Write-Host "`nAll updates from version 1 work."
