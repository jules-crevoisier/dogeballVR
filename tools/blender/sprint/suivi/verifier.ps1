[CmdletBinding()]
param(
    [switch]$Voir,
    [switch]$Controle,
    [string]$Studio = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'Dogeball-Studio'),
    [string]$Godot = "$env:LOCALAPPDATA\DogeVRTools\Godot_v4.3-stable_mono_win64\Godot_v4.3-stable_mono_win64_console.exe",
    [string]$FFmpeg = "$env:LOCALAPPDATA\DogeVRTools\ffmpeg.exe"
)
$ErrorActionPreference = 'Stop'
$Studio = (Resolve-Path -LiteralPath $Studio).Path
$out = Join-Path $Studio 'Suivi'
New-Item -ItemType Directory -Force -Path $out | Out-Null
foreach ($asset in 'Robot\Intercepteur.glb','Robot\Paumes.json','Balle\Core.glb') {
    if (!(Test-Path -LiteralPath (Join-Path $Studio $asset) -PathType Leaf)) {
        throw "Fichier absent : $asset"
    }
}
if (!(Test-Path -LiteralPath $Godot -PathType Leaf)) {
    throw 'Indiquer le chemin de Godot 4.3 avec -Godot.'
}

if ($Voir) {
    $ui = $Godot.Replace('_console.exe','.exe')
    if (!(Test-Path -LiteralPath $ui)) { $ui = $Godot }
    Start-Process -FilePath $ui -ArgumentList @('--path',('"{0}"' -f $PSScriptRoot),'--',('--studio="{0}"' -f $Studio))
    return
}

function Invoke-SuiviStudio {
    param([string]$Name,[string[]]$Params,[string]$Mode)
    $log = Join-Path $out "$Name.log"
    $err = Join-Path $out "$Name.err"
    $arguments = @('--path',('"{0}"' -f $PSScriptRoot)) + $Params + @('--',('--studio="{0}"' -f $Studio),$Mode)
    $p = Start-Process -FilePath $Godot -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait -RedirectStandardOutput $log -RedirectStandardError $err
    if (($p.ExitCode -ne 0) -or (Select-String -Path $err -Pattern 'ERROR:' -Quiet)) {
        Get-Content -LiteralPath $log -Tail 10
        Get-Content -LiteralPath $err -Tail 15
        throw "Echec du controle $Name. Voir $out"
    }
}

Invoke-SuiviStudio -Name rig -Params @('--headless','--quit-after','3') -Mode '--controle'
$report = Get-Content -Raw -LiteralPath (Join-Path $out 'Controle.json') | ConvertFrom-Json
$tests = @($report.PSObject.Properties | ForEach-Object { $_.Value })
$count = ($tests | Measure-Object -Property samples -Sum).Sum
if (($tests.Count -ne 7) -or ($count -ne 287)) { throw "Controle incomplet. Voir $out" }
Write-Output ("{0} poses. Ecart maximum aux paumes {1:F5} mm. A la prise {2:F5} mm." -f $count, ($tests | Measure-Object -Property max_palm_mm -Maximum).Maximum, ($tests | Measure-Object -Property max_contact_mm -Maximum).Maximum)
if ($Controle) { return }
if (!(Test-Path -LiteralPath $FFmpeg -PathType Leaf)) {
    throw 'Indiquer le chemin de FFmpeg avec -FFmpeg.'
}

$hidden = @('--resolution','1600x1100','--position','-3800,-1800')
Invoke-SuiviStudio -Name capture -Params ($hidden + @('--quit-after','200')) -Mode '--captures'
$avi = Join-Path $out "Mouvement-$PID.avi"
$video = Join-Path $out 'Suivi.mp4'
Invoke-SuiviStudio -Name film -Params ($hidden + @('--quit-after','505','--fixed-fps','40','--write-movie',('"{0}"' -f $avi))) -Mode '--film'
& $FFmpeg -hide_banner -loglevel error -y -i $avi -frames:v 500 -c:v libx264 -an -crf 16 -preset fast -threads 3 -pix_fmt yuv420p -movflags +faststart $video
if ($LASTEXITCODE -ne 0) { throw "Echec de l'encodage video. Source conservee : $avi" }
& $FFmpeg -hide_banner -loglevel error -y -i $video -vf "select='eq(mod(n\,100)\,8)+eq(mod(n\,100)\,49)+eq(mod(n\,100)\,92)',scale=420:-2,tile=3x5" -frames:v 1 (Join-Path $out 'Vignettes.png')
if ($LASTEXITCODE -ne 0) { throw "Echec des vignettes. Voir $out" }
Remove-Item -LiteralPath $avi
Write-Output $video

