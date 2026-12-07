# =====================================================================
# MedicalApp Android - ajoute / met a jour l'application native (.NET MAUI) :
# prend medicalapp-natif.zip (Telechargements, Bureau ou ce dossier), copie le dossier "maui"
# et la compilation GitHub (.github\workflows\build.yml), puis lance publier.ps1.
# A placer a cote de publier.ps1.
# =====================================================================
$scriptName = "maj-natif.ps1 (MedicalApp Android)"
Write-Host "=== $scriptName ===" -ForegroundColor Yellow
Set-Location $PSScriptRoot
if (-not (Test-Path (Join-Path $PSScriptRoot "publier.ps1"))) { Write-Host "Place ce script dans le meme dossier que publier.ps1, puis relance-le." -ForegroundColor Red; exit }

$places = @($PSScriptRoot, (Join-Path $env:USERPROFILE "Downloads"), (Join-Path $env:USERPROFILE "Desktop"), [Environment]::GetFolderPath("Desktop"))
$zip = $places | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem -Path $_ -Filter "medicalapp-natif*.zip" -File -ErrorAction SilentlyContinue } |
       Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $zip) { Write-Host "Fichier medicalapp-natif.zip introuvable (Telechargements, Bureau ou ce dossier)." -ForegroundColor Red; exit }
Write-Host "Mise a jour avec : $($zip.FullName)"

$tmp = Join-Path $env:TEMP ("natif-" + (Get-Date -Format "yyyyMMddHHmmss"))
Expand-Archive -Path $zip.FullName -DestinationPath $tmp -Force
$src = $tmp
if (-not (Test-Path (Join-Path $src "maui"))) {
    $sub = Get-ChildItem $tmp -Directory | Where-Object { Test-Path (Join-Path $_.FullName "maui") } | Select-Object -First 1
    if ($sub) { $src = $sub.FullName } else { Write-Host "Le ZIP ne contient pas le dossier maui : arret, rien n'a ete modifie." -ForegroundColor Red; exit }
}

$dst = Join-Path $PSScriptRoot "maui"
if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
Copy-Item (Join-Path $src "maui") $dst -Recurse
Write-Host "Dossier maui mis a jour." -ForegroundColor Green
$wf = Join-Path $src ".github\workflows\build.yml"
if (Test-Path $wf) {
    New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot ".github\workflows") | Out-Null
    Copy-Item $wf (Join-Path $PSScriptRoot ".github\workflows\build.yml") -Force
    Write-Host "Compilation GitHub mise a jour." -ForegroundColor Green
}
Remove-Item $tmp -Recurse -Force

& (Join-Path $PSScriptRoot "publier.ps1")
Write-Host "=== fin $scriptName ===" -ForegroundColor Yellow
