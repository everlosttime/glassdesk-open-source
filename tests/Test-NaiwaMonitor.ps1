# Exercises the companion's motion without showing a test window or moving the pointer.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$CompanionAssembly,
    [Parameter(Mandatory = $true)][string]$AssetDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$flags = [Reflection.BindingFlags]'Instance,Static,Public,NonPublic'
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $CompanionAssembly).Path)
$null = $assembly.GetType('NaiwaDesktop.Native', $true).GetMethod('SetProcessDPIAware', $flags).Invoke($null, $null)
$pointerMonitor = [Windows.Forms.Screen]::FromPoint([Windows.Forms.Cursor]::Position)
$monitor = [Windows.Forms.Screen]::AllScreens | Where-Object { -not $_.Primary -and $_.DeviceName -ne $pointerMonitor.DeviceName } |
    Select-Object -First 1
if (-not $monitor) { throw 'This test requires a secondary screen with the pointer on a different display.' }

$area = $monitor.WorkingArea
$state = Join-Path ([IO.Path]::GetTempPath()) ('GlassDesk-Naiwa-Monitor-' + [Guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($state)

$assets = $null
$pet = $null
$script:failures = 0
function Check([bool]$Condition, [string]$Name) {
    if ($Condition) { Write-Output "PASS: $Name" }
    else { Write-Output "FAIL: $Name"; $script:failures++ }
}

try {
    $settings = $assembly.GetType('NaiwaDesktop.Settings', $true)
    $settings.GetMethod('UseManagedState', $flags).Invoke($null, [object[]]@($state.PSObject.BaseObject))
    [IO.File]::WriteAllLines((Join-Path $state 'settings.ini'), [string[]]@("x=$($area.Left + 80)", "y=$($area.Top + 80)"))
    $assets = [Activator]::CreateInstance($assembly.GetType('NaiwaDesktop.Assets', $true),
        $flags, $null, [object[]]@((Resolve-Path -LiteralPath $AssetDirectory).Path), $null)
    $petType = $assembly.GetType('NaiwaDesktop.PetWindow', $true)
    $pet = [Activator]::CreateInstance($petType, $flags, $null, [object[]]@($assets, $false, $true, $true), $null)
    $start = $pet.Location
    Check ($start.X -eq $area.Left + 80) 'The pet starts on the secondary display.'
    $motion = $petType.GetField('Motion', $flags).GetValue($pet)
    $startWalk = $motion.GetType().GetMethod('StartWalk', $flags)
    $walk = $petType.GetMethod('UpdateWalkMove', $flags)
    $walkTime = $petType.GetField('lastWalkTick', $flags)

    $startWalk.Invoke($motion, [object[]]@(0.0, 1))
    $walkTime.SetValue($pet, -1.0)
    $walk.Invoke($pet, $null)
    Check ($pet.Left -eq $start.X + 12) 'Auto-walking stays on the pet screen while the cursor is elsewhere.'

    $pet.Location = [Drawing.Point]::new($area.Left, $start.Y)
    $startWalk.Invoke($motion, [object[]]@(0.0, -1))
    $walkTime.SetValue($pet, -1.0)
    $walk.Invoke($pet, $null)
    $direction = $motion.GetType().GetField('WalkDir', $flags).GetValue($motion)
    Check ($pet.Left -eq $area.Left -and $direction -eq 1) 'Walking toward the adjacent screen reverses at the boundary.'

    $floor = $area.Bottom - $pet.Height
    $pet.Location = [Drawing.Point]::new($start.X, $floor - 8)
    $petType.GetField('gravityFalling', $flags).SetValue($pet, $true)
    $petType.GetField('gravityVy', $flags).SetValue($pet, 0.0)
    $petType.GetField('lastGravityTick', $flags).SetValue($pet, -1.0)
    $petType.GetMethod('UpdateGravity', $flags).Invoke($pet, $null)
    Check ($pet.Top -eq $floor) 'Gravity lands on the floor of the pet screen.'

    $pet.Location = $start
    $petType.GetMethod('SetEdge', $flags).Invoke($pet, [object[]]@($true))
    $currentScreen = [Windows.Forms.Screen]::FromRectangle($pet.Bounds)
    Check ($currentScreen.DeviceName -eq $monitor.DeviceName) 'Docking at the screen edge stays on the pet screen.'
    $pet.Location = $start
    $petType.GetMethod('SetEdge', $flags).Invoke($pet, [object[]]@($false))
    $currentScreen = [Windows.Forms.Screen]::FromRectangle($pet.Bounds)
    Check ($currentScreen.DeviceName -eq $monitor.DeviceName) 'Returning to the normal position stays on the pet screen.'
    Check (-not $pet.Visible) 'The test window never needs to be shown.'
}
finally {
    if ($pet) { $pet.Dispose() }
    if ($assets) { $assets.Dispose() }
    Get-ChildItem -LiteralPath $state -File | ForEach-Object { [IO.File]::Delete($_.FullName) }
    [IO.Directory]::Delete($state)
}
if ($script:failures) { exit 1 }
