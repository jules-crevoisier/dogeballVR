[CmdletBinding()]
param([switch]$Film,[string]$Studio="$HOME\Documents\Dogeball-Studio",
    [string]$Tools="$env:LOCALAPPDATA\DogeVRTools")
$ErrorActionPreference='Stop'
$cache=Join-Path $Tools "Etude-Sprint"
$out=Join-Path $Studio 'Suivi'
New-Item -ItemType Directory -Force $cache,$out | Out-Null
$g=Join-Path $Tools 'Godot_v4.3-stable_mono_win64\Godot_v4.3-stable_mono_win64_console.exe'
foreach ($name in 'validation.gd','suivi.gd','sol.gdshader','studio.gdshader') {
    Copy-Item -LiteralPath "$PSScriptRoot\suivi\$name" -Destination $cache
}
foreach ($name in 'coque.gdshader','fil.gdshader','flux.gd','forces.gd','moteur.gd') {
    Copy-Item -LiteralPath "$PSScriptRoot\effets\$name" -Destination $cache
}
Copy-Item -LiteralPath "$PSScriptRoot\plateau.gd" -Destination $cache
$project=[IO.File]::ReadAllText("$PSScriptRoot\suivi\project.godot").Replace('1600','1440').Replace('1100','900')
$scene=[IO.File]::ReadAllText("$PSScriptRoot\suivi\validation.tscn").Replace('res://validation.gd','res://plateau.gd')
[IO.File]::WriteAllText("$cache\project.godot",$project)
[IO.File]::WriteAllText("$cache\validation.tscn",$scene)
$arguments=@('--path',('"{0}"' -f $cache),'--position','-3200,-1800','--resolution','1440x900','--fixed-fps','48')
if ($Film) {$arguments+=@('--write-movie',('"{0}\Plateau.avi"' -f $cache))}
$arguments+=@('--quit-after','475','--',('--studio="{0}"' -f $Studio))
if (!$Film) {$arguments+='--captures'}
$p=Start-Process -FilePath $g -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait -RedirectStandardOutput "$cache\plateau.log" -RedirectStandardError "$cache\plateau.err"
if($p.ExitCode -ne 0 -or (Select-String -Path "$cache\plateau.err" -Pattern 'ERROR:' -Quiet)){
    Get-Content "$cache\plateau.err" -Tail 15
    throw "Rendu incomplet"
}
if($Film) {
    & "$Tools\ffmpeg.exe" -hide_banner -loglevel error -y -i "$cache\Plateau.avi" -frames:v 468 -c:v libx264 -an -crf 15 -preset fast -threads 4 -pix_fmt yuv420p -movflags +faststart "$out\En-main.mp4"
    if($LASTEXITCODE){throw "Encodage incomplet"}
    Remove-Item -LiteralPath "$cache\Plateau.avi"
}
Get-ChildItem "$out\En-main*" | Select-Object Name,Length
