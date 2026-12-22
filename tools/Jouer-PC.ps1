param(
    [string]$Godot = "$env:LOCALAPPDATA\DogeVRTools\Godot_v4.3-stable_mono_win64\Godot_v4.3-stable_mono_win64.exe",
    [switch]$Verifier,
    [switch]$Importer
)
# Client clavier/souris. Ce lanceur n'ouvre ni port reseau ni connexion au casque.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$localSDK = "$env:LOCALAPPDATA\DogeVRTools\sdk"
if (Test-Path -LiteralPath "$localSDK\dotnet.exe") {
    $env:DOTNET_ROOT = $localSDK
    $env:Path = "$localSDK;$env:Path"
}
if (-not (Test-Path -LiteralPath $Godot)) {
    $binary = Get-Command godot.exe -ErrorAction SilentlyContinue
    if ($null -eq $binary) { throw 'Preciser -Godot avec le chemin de Godot 4.3 .NET.' }
    $Godot = $binary.Source
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path
Push-Location -LiteralPath $root
try {
    & dotnet build -v quiet
    if ($LASTEXITCODE) { throw 'Compilation impossible.' }
    if ($Importer -or -not (Test-Path -LiteralPath '.godot\imported')) {
        Write-Host 'Preparation des modeles et des textures...'
        $import = Start-Process -FilePath $Godot -ArgumentList '--headless','--xr-mode','off','--import' -WindowStyle Hidden -WorkingDirectory $root -Wait -PassThru
        if ($import.ExitCode -ne 0) { throw "Echec de l'import Godot." }
    }
    $client = @('--','--pc','--mode=tuto','--salon')
    if ($Verifier) {
        # Parcours automatique des huit exercices, avec retour a l'accueil.
        $env:HALLE_REVIEW = ''
        $log = Join-Path $env:TEMP ("Dogeball-Test-" + [Guid]::NewGuid().ToString('N'))
        $run = @('--xr-mode','off','--audio-driver','Dummy','--resolution','960x540','--fixed-fps','36',
            '--quit-after','1750','--disable-vsync','--script','res://tools/blender/halle/exercices.gd') + $client
        $probe = Start-Process -FilePath $Godot -ArgumentList $run -WindowStyle Hidden -WorkingDirectory $root -Wait -PassThru -RedirectStandardOutput "$log.out" -RedirectStandardError "$log.err"
        Get-Content -LiteralPath "$log.out" -Encoding UTF8 -Tail 4
        if ($probe.ExitCode -ne 0 -or -not (Select-String -Quiet -SimpleMatch 'Parcours 8/8 retour=true' -LiteralPath "$log.out") -or
                (Select-String -Quiet -Pattern 'SCRIPT ERROR|SHADER ERROR|Failed to load|Failed loading|Cannot open' -LiteralPath "$log.err")) {
            Get-Content -LiteralPath "$log.err" -First 10
            throw "Echec du parcours. Voir $log.out et $log.err."
        }
        Write-Host "Verification terminee. Journal $log.out"
    }
    else {
        $run = @('--xr-mode','off','--resolution','1600x900','--max-fps','72') + $client
        Start-Process -FilePath $Godot -ArgumentList $run -WorkingDirectory $root
    }
}
finally { Pop-Location }
