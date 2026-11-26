# =====================================================================
# MedicalApp Android - met a jour l'application mobile :
# prend le ZIP site-mobile-vX.zip le plus recent (Telechargements, Bureau ou ce dossier),
# remplace le contenu du dossier "site" puis lance publier.ps1.
# A placer a cote de publier.ps1.
# =====================================================================
$scriptName = "maj-mobile.ps1 (MedicalApp Android)"
Write-Host "=== $scriptName ===" -ForegroundColor Yellow
Set-Location $PSScriptRoot

if (-not (Test-Path (Join-Path $PSScriptRoot "publier.ps1"))) {
    Write-Host "Place ce script dans le meme dossier que publier.ps1, puis relance-le." -ForegroundColor Red; exit
}

$places = @($PSScriptRoot, (Join-Path $env:USERPROFILE "Downloads"), (Join-Path $env:USERPROFILE "Desktop"), [Environment]::GetFolderPath("Desktop"))
$zip = $places | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem -Path $_ -Filter "site-mobile-v*.zip" -File -ErrorAction SilentlyContinue } |
       Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $zip) { Write-Host "Aucun fichier site-mobile-v*.zip trouve (Telechargements, Bureau ou ce dossier)." -ForegroundColor Red; exit }
Write-Host "Mise a jour avec : $($zip.FullName)"

# Verification du contenu avant de toucher au dossier site
$tmp = Join-Path $env:TEMP ("site-maj-" + (Get-Date -Format "yyyyMMddHHmmss"))
Expand-Archive -Path $zip.FullName -DestinationPath $tmp -Force
$src = $tmp
if (-not (Test-Path (Join-Path $src "index.html"))) {
    $sub = Get-ChildItem $tmp -Directory | Where-Object { Test-Path (Join-Path $_.FullName "index.html") } | Select-Object -First 1
    if ($sub) { $src = $sub.FullName } else { Write-Host "Le ZIP ne contient pas index.html : arret, rien n'a ete modifie." -ForegroundColor Red; exit }
}

# Remplacement des fichiers de l'application (le dossier .well-known et .nojekyll sont conserves)
$site = Join-Path $PSScriptRoot "site"
Get-ChildItem $src -File | ForEach-Object { Copy-Item $_.FullName (Join-Path $site $_.Name) -Force; Write-Host ("  " + $_.Name) }
Remove-Item $tmp -Recurse -Force
Write-Host "Dossier site mis a jour." -ForegroundColor Green

& (Join-Path $PSScriptRoot "publier.ps1")
Write-Host "=== fin $scriptName ===" -ForegroundColor Yellow
