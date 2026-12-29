# Installs an old version, updates it while the app runs, and uninstalls it. Runs in CI.
# An update can run several rounds, because closing the running app depends on timing.
# Each part is a step of its own in CI, so that it is clear where it stops.
param([Parameter(Mandatory)] [ValidateSet('install', 'inside', 'update', 'uninstall')] [string] $Part, [Parameter(Mandatory)] [string] $Msi, [string] $Old, [int] $Rounds = 1)
$ErrorActionPreference = 'Stop'
$profile = "$env:APPDATA\Dockhand\profile.json"
$logs = "$env:LOCALAPPDATA\Dockhand\logs"

function Check([string] $what, $ok) {
    if (-not $ok) { throw "Failed: $what" }
    Write-Host "ok  $what"
}
function Until([scriptblock] $test, [int] $seconds = 30) {
    $end = (Get-Date).AddSeconds($seconds)
    do { if (& $test) { return $true }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $end)
    $false
}
function Msi([string] $what, [string] $file, [string] $name) {
    $file = (Resolve-Path $file).Path # msiexec takes no forward slashes
    $log = "msi-$name.log"
    $p = Start-Process msiexec -ArgumentList "$what `"$file`" /qn /norestart /l*v $log" -PassThru
    $null = $p.Handle # keeps the exit code
    $done = $p.WaitForExit(120000)
    # What Windows Installer did about running programs and restarts
    Get-Content $log | Select-String 'RESTART MANAGER|REBOOT|CloseApp|Info 1903|Dockhand (did|was) not|Return value 3' | Select-Object -First 40 | ForEach-Object { Write-Host "    $_" }
    Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 1074, 6008, 41; StartTime = (Get-Date).AddMinutes(-5) } -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    $($_.TimeCreated) $($_.Message)" }
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Microsoft-Windows-RestartManager'; StartTime = (Get-Date).AddSeconds(-30) } -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    $($_.TimeCreated) $($_.Message)" }
    if (-not $done) {
        Get-Content $log -Tail 40 | Write-Host
        Get-Process msiexec, Dockhand -ErrorAction SilentlyContinue | Format-Table Id, Name, StartTime | Out-String | Write-Host
    }
    Check "$name ends within two minutes" $done
    Check "$name ends without an error or a restart ($($p.ExitCode))" ($p.ExitCode -eq 0)
}
function App { Get-Process Dockhand -ErrorAction SilentlyContinue | Select-Object -First 1 }
function Entry { Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' | Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -eq 'Dockhand' } }
# Whether the version of $Msi, such as 0.1.1.msi, is installed. Windows lists it as 0.1.1.0.
function IsNew { ([version](Entry).DisplayVersion).ToString(3) -eq [IO.Path]::GetFileNameWithoutExtension($Msi) }
function Task { schtasks /Query /TN Dockhand 2>&1 | Out-Null; $LASTEXITCODE -eq 0 }

if ($Part -eq 'install') {
    Msi '/i' $Msi 'install'
    Check 'it starts by itself' (Until { App })
    Check "from Program Files ($((App).Path))" ((App).Path -like "$env:ProgramFiles\*\Dockhand.exe" -or (App).Path -like "$env:ProgramFiles\Dockhand\Dockhand.exe")
    Check 'with its own data' (Until { Test-Path $logs })
    Check 'the Start menu has it' (Get-ChildItem "$env:ProgramData\Microsoft\Windows\Start Menu\Programs" -Recurse -Filter 'Dockhand*.lnk')
    Check 'Windows starts it at logon' (Task)
    Check "Windows lists it once ($((Entry).DisplayVersion))" (@(Entry).Count -eq 1)
}

# The way a person updates: with the button in the app
if ($Part -eq 'inside') {
    $path = (App).Path
    & "$PSScriptRoot/../../deck/otter-kit/scripts/update-test.ps1" -Exe $path -Arguments edit -First WizardSkip -Data "$env:LOCALAPPDATA\Dockhand" -Msi (Resolve-Path $Msi).Path -Version ([IO.Path]::GetFileNameWithoutExtension($Msi))
    Check "only the new version is listed ($((Entry).DisplayVersion))" (@(Entry).Count -eq 1 -and (IsNew))
}

if ($Part -eq 'update') {
    foreach ($round in 1..$Rounds) {
        if (IsNew) { # the new one is there already, from the round before
            Msi '/x' $Msi 'uninstall'
            Msi '/i' $Old 'install'
            Check "round $round, the old version runs" (Until { App })
        }
        $exe = (App).Path
        $before = (App).Id
        $version = (Entry).DisplayVersion
        # Whatever the user has set up must survive an update
        if (-not (Test-Path $profile)) { Start-Sleep 3 }
        Check 'the profile exists' (Test-Path $profile)
        $created = (Get-Item $profile).CreationTimeUtc
        Msi '/i' $Msi 'update'
        Check 'the new version runs' (Until { (App) -and (App).Id -ne $before })
        Check "only the new version is listed ($version, now $((Entry).DisplayVersion))" (@(Entry).Count -eq 1 -and [version](Entry).DisplayVersion -gt $version)
        Check 'the exe is the new one' ((Get-Item $exe).VersionInfo.FileVersion -like "$((Entry).DisplayVersion)*")
        Check 'the profile is still the same file' ((Get-Item $profile).CreationTimeUtc -eq $created)
        Check 'it still starts with Windows' (Task)
        Check 'only one copy runs' (@(Get-Process Dockhand -ErrorAction SilentlyContinue).Count -eq 1)
    }
}

if ($Part -eq 'uninstall') {
    Msi '/x' $Msi 'uninstall'
    Check 'it no longer runs' (Until { -not (App) })
    # For a folder that is gone, Get-ChildItem -Recurse would search all of Program Files, which takes minutes.
    $left = "$env:ProgramFiles\Made by Otters", "$env:ProgramFiles\Dockhand" | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem $_ -Recurse -Filter 'Dockhand.exe' }
    Check 'the program is gone' (-not $left)
    Check 'Windows no longer starts it' (-not (Task))
    Check 'it is no longer listed' (-not (Entry))
    Check 'the profile is still there' (Test-Path $profile)
    $crash = "$logs\editor-error.log"
    if (Test-Path $crash) { Get-Content $crash | Write-Host }
    Check 'the editor logged no errors' (-not (Test-Path $crash))
}

# schtasks leaves its own exit code behind, and pwsh would end the step with it.
exit 0
