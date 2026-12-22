param(
    [switch]$ReseauLocal,
    [switch]$Tribunes,
    [switch]$Intercepteur,
    [switch]$Binome,
    [string]$Godot = "$env:LOCALAPPDATA\DogeVRTools\Godot_v4.3-stable_mono_win64\Godot_v4.3-stable_mono_win64.exe",
    [string]$Adb = "$env:ProgramFiles\Meta VR Developer Hub\resources\bin\adb.exe"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$localSDK = "$env:LOCALAPPDATA\DogeVRTools\sdk"
if (Test-Path -LiteralPath "$localSDK\dotnet.exe") {
    $env:DOTNET_ROOT = $localSDK
    $env:Path = "$localSDK;$env:Path"
}
if (-not (Test-Path -LiteralPath $Godot)) { throw "Preciser -Godot avec le chemin de Godot 4.3 .NET." }
Push-Location -LiteralPath $root
$linked = @()
try {
    & dotnet build -v quiet
    if ($LASTEXITCODE) { throw "Compilation impossible." }
    if ($Intercepteur -or -not (Test-Path -LiteralPath ".godot\imported")) {
        Start-Process -FilePath $Godot -WindowStyle Hidden -ArgumentList '--headless','--xr-mode','off','--import' -Wait
    }
    $encoder = "$env:LOCALAPPDATA\DogeVRTools\ffmpeg.exe"
    if (Test-Path -LiteralPath $encoder) { $env:DOGEBALL_FFMPEG = $encoder }
    $options = @('--xr-mode','off','--resolution','1600x900','--max-fps','72','--','--pc','--host')
    if ($Tribunes) { $options += '--tribune' }
    if ($Binome) { $options += @('--entrainement','--binome') }
    if ($Intercepteur) { $options += '--intercepteur' }
    if ($ReseauLocal) { $options += '--lan' }
    else {
        if (-not (Test-Path -LiteralPath $Adb)) { throw "Preciser -Adb avec le chemin de adb.exe." }
        $devices = @(& $Adb devices | ForEach-Object { if ($_ -match '^(\S+)\s+device$') { $Matches[1] } })
        $found = $false
        foreach ($device in $devices) {
            $model = & $Adb -s $device shell getprop ro.product.model
            if ($model -notmatch 'Quest') { continue }
            $found = $true
            $routes = & $Adb -s $device reverse --list
            if ($routes -match 'tcp:39710\s+tcp:39710') { continue }
            & $Adb -s $device reverse --no-rebind tcp:39710 tcp:39710
            if ($LASTEXITCODE) { throw "Port USB 39710 indisponible." }
            $linked += $device
        }
        if (-not $found) { throw "Branche le Quest et autorise le debogage USB." }
    }
    Start-Process -FilePath $Godot -WorkingDirectory $root -ArgumentList $options -Wait
}
finally {
    foreach ($device in $linked) { & $Adb -s $device reverse --remove tcp:39710 }
    Pop-Location
}
