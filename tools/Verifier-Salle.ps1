param(
    [string]$Godot = "$env:LOCALAPPDATA\DogeVRTools\Godot_v4.3-stable_mono_win64\Godot_v4.3-stable_mono_win64.exe",
    [string]$Regie,
    [switch]$Intercepteur,
    [switch]$Enregistrer,
    [switch]$PoigneeSeule,
    [switch]$Lob,
    [switch]$Duo,
    [switch]$Binome,
    [switch]$Paniers,
    [ValidateSet('halle','tribune','ecluse','forges')][string]$Terrain = 'tribune',
    [ValidateSet('salle','manches','suivi','libre','tout')][string]$Essai = 'tout',
    [ValidateSet('Regie','Quest0','Quest2','aucune')][string]$Images = 'aucune',
    [string]$Sortie = (Join-Path $env:TEMP ('Dogeball-QA-' + (Get-Date -Format 'yyyyMMdd-HHmmss')))
)
# Banc exclusivement local. Le jeu en salle emploie 39710. Ces essais se
# connectent sur 127.0.0.1:39714 et ne modifient pas la derniere adresse du casque.
$ErrorActionPreference = 'Stop'
if ($Paniers -and (!$Binome -or $Terrain -ne 'tribune')) {
    throw 'Utiliser -Paniers avec -Essai libre -Binome sur Les Tribunes.'
}
if ($Binome -and ($Essai -ne 'libre' -or $Duo)) {
    throw 'Utiliser -Binome avec -Essai libre et sans -Duo.'
}
$root = Split-Path -Parent $PSScriptRoot
$localSDK = "$env:LOCALAPPDATA\DogeVRTools\sdk"
if (Test-Path -LiteralPath "$localSDK\dotnet.exe") {
    $env:DOTNET_ROOT = $localSDK
    $env:Path = "$localSDK;$env:Path"
}
if (-not (Test-Path -LiteralPath $Godot)) {
    $cmd = Get-Command godot.exe -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'Preciser le chemin de Godot 4.3 .NET avec -Godot.' }
    $Godot = $cmd.Source
}
$Godot = (Resolve-Path -LiteralPath $Godot).Path
if ($Regie) { $Regie = (Resolve-Path -LiteralPath $Regie).Path }
$oldCapture = $env:HALLE_SHOOT
$oldRoot = $env:HALLE_REVIEW
if (Get-NetTCPConnection -LocalPort 39714 -State Listen -ErrorAction SilentlyContinue) { throw 'Banc deja ouvert sur le port 39714.' }
$Sortie = [IO.Path]::GetFullPath($Sortie)
Push-Location -LiteralPath $root
try {
    & dotnet build -v quiet
    if ($LASTEXITCODE) { throw 'Compilation impossible.' }
    if (-not (Test-Path -LiteralPath '.godot\imported')) {
        $prep=Start-Process -FilePath $Godot -ArgumentList '--headless --xr-mode off --import --quit' -WindowStyle Hidden -WorkingDirectory $root -Wait -PassThru
        if ($prep.ExitCode) { throw 'Import impossible.' }
    }
    $names = if ($Essai -eq 'tout') { 'salle','manches','suivi' } else { $Essai }
    foreach ($case in $names) {
        $env:HALLE_SHOOT=$Images
        $dir=Join-Path $Sortie $case
        $env:HALLE_REVIEW=$dir
        New-Item -Path $dir -ItemType Directory -Force | Out-Null
        $script=(Resolve-Path -LiteralPath "tools\blender\halle\$case.gd").Path
        $runs=[ordered]@{}
        $results=@()
        Write-Host "Essai $case. Journaux dans $dir"
        foreach ($seat in 'Regie','Quest0','Quest2') {
            $bin=if ($seat -eq 'Regie' -and $Regie) {$Regie} else {$Godot}
            $opts='--xr-mode off --disable-vsync --audio-driver Dummy --resolution 1280x720 --max-fps 64 --quit-after 7800'
            if ($seat -ne $Images) { $opts+=' --disable-render-loop' }
            $flags=if ($seat -eq 'Regie') {
                '-- --pc --room-test --host --tribune --mode=spectacle'
            } elseif ($case -eq 'salle' -and $seat -eq 'Quest2') {
                '-- --pc --room-test --gaucher --mode=tuto --join=127.0.0.1'
            } else {
                '-- --pc --room-test --salon --mode=tuto --join=127.0.0.1'
            }
            if ($case -eq 'libre') {
                if ($seat -eq 'Regie') { $flags=$flags.Replace('--tribune',"--$Terrain --entrainement") }
                $flags+=" --attendu=$Terrain"
                if ($Duo) { $flags+=' --duo' }
                # Seule la regie choisit le mode. Les clients doivent le recevoir par le reseau.
                if ($Binome) {
                    if ($seat -eq 'Regie') { $flags+=' --binome' }
                    else { $flags+=' --attendu-binome' }
                }
            }
            if ($seat -eq 'Regie' -and $Intercepteur) { $flags+=' --intercepteur' }
            if ($seat -eq 'Regie' -and $Enregistrer) { $flags+=' --record-check' }
            if ($seat -ne 'Regie' -and $PoigneeSeule) { $flags+=' --grip-only' }
            if ($Lob) { $flags+=' --test-lob' }
            if ($Paniers) { $flags+=' --test-paniers' }
            $argsGame=$opts+' --script "'+$script+'" '+$flags
            $runs[$seat]=Start-Process -FilePath $bin -WindowStyle Hidden -WorkingDirectory $root -ArgumentList $argsGame -PassThru -RedirectStandardOutput "$dir\$seat.out" -RedirectStandardError "$dir\$seat.err"
            # Windows PowerShell doit conserver un handle avant la fermeture du processus.
            $null=$runs[$seat].Handle
            if ($seat -eq 'Regie') {
                $limit=(Get-Date).AddSeconds(30)
                do {
                    Start-Sleep -Milliseconds 180
                    $listening=Select-String -Quiet -SimpleMatch '39714' -Path "$dir\$seat.out"
                } until ($listening -or $runs[$seat].HasExited -or (Get-Date) -ge $limit)
                if (-not $listening) { throw "Serveur indisponible. Voir $dir\$seat.err" }
            } elseif ($seat -eq 'Quest0') {
                # L'ordre de chargement graphique ne doit pas inverser les deux
                # clients, en particulier quand un seul a un rendu activé.
                $limit=(Get-Date).AddSeconds(18)
                do {
                    Start-Sleep -Milliseconds 150
                    $joined=Select-String -Quiet -SimpleMatch '[Salle] joueur 0 connecté' -Path "$dir\Regie.out" -Encoding UTF8
                } until ($joined -or $runs[$seat].HasExited -or (Get-Date) -ge $limit)
                if (-not $joined) { throw "Premier casque indisponible. Voir $dir\Quest0.err" }
            }
        }
        foreach ($id in $runs.Keys) {
            $process=$runs[$id]
            if (-not $process.WaitForExit(115000)) { throw "$id hors delai." }
            $process.WaitForExit()
            $check=Select-String -Path "$dir\$id.out" -Pattern "\[Banc\] $id OK "
            $errorsInGame=Select-String -Path "$dir\$id.err" -Pattern 'SHADER ERROR|SCRIPT ERROR|Unhandled exception|signal [0-9]+|Failed loading|Cannot open'
            if ($process.ExitCode -ne 0 -or -not $check -or $errorsInGame) {
                Write-Host "$id Sortie $($process.ExitCode) Validation $([bool]$check) Erreurs $([bool]$errorsInGame)"
                Get-Content -LiteralPath "$dir\$id.err" -Encoding UTF8 -Tail 6
                Get-Content -LiteralPath "$dir\$id.out" -Encoding UTF8 -Tail 4
                $results+=$id
            } else { Write-Host $check.Line }
        }
        if ($results.Count) { throw "Echec de $case pour $($results -join ', ')." }
    }
} finally {
    $env:HALLE_SHOOT=$oldCapture
    $env:HALLE_REVIEW=$oldRoot
    Pop-Location
}
