param([string]$Destination = (Join-Path $PSScriptRoot 'apercu'))
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'maquettes.html.in') -Raw -Encoding utf8
$assets = @{
    FONT = 'assets/fonts/Anton-Regular.ttf'
    SHOT = 'assets/audio/h10_tir0.wav'
    HIT = 'assets/audio/h10_mousse.wav'
    SCORE = 'assets/audio/h10_panier.wav'
}
foreach ($key in $assets.Keys) {
    $data = [IO.File]::ReadAllBytes((Join-Path $root $assets[$key]))
    $source = $source.Replace("__$($key)__", [Convert]::ToBase64String($data))
}
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$source | Set-Content -LiteralPath (Join-Path $Destination 'Terrains.html') -Encoding utf8
Copy-Item -LiteralPath (Join-Path $root 'assets/fonts/OFL.txt') -Destination (Join-Path $Destination 'OFL.txt') -Force
