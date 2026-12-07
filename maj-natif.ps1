# =====================================================================
# MedicalApp Android - maj-natif.ps1 (version 2)
# Cherche tous les medicalapp-natif*.zip (Telechargements, Bureau, ce dossier),
# garde celui qui porte le numero de version le plus eleve (fichier maui\VERSION.txt),
# copie le dossier "maui" et la compilation GitHub, puis lance publier.ps1.
# A placer a cote de publier.ps1.
# =====================================================================
$scriptName = "maj-natif.ps1 (version 2)"
Write-Host "=== $scriptName ===" -ForegroundColor Yellow
Set-Location $PSScriptRoot
if (-not (Test-Path (Join-Path $PSScriptRoot "publier.ps1"))) { Write-Host "Place ce script dans le meme dossier que publier.ps1, puis relance-le." -ForegroundColor Red; exit }
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-ZipVersion($path) {
    try {
        $z = [System.IO.Compression.ZipFile]::OpenRead($path)
        $e = $z.Entries | Where-Object { $_.FullName -replace '\\','/' -match '(^|/)maui/VERSION\.txt$' } | Select-Object -First 1
        $v = 0
        if ($e) { $r = New-Object System.IO.StreamReader($e.Open()); $txt = $r.ReadToEnd(); $r.Close(); if ($txt -match 'natif-(\d+)') { $v = [int]$Matches[1] } }
        $z.Dispose(); return $v
    } catch { return -1 }
}

$places = @($PSScriptRoot, (Join-Path $env:USERPROFILE "Downloads"), (Join-Path $env:USERPROFILE "Desktop"), [Environment]::GetFolderPath("Desktop")) | Select-Object -Unique
$zips = $places | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem -Path $_ -Filter "medicalapp-natif*.zip" -File -ErrorAction SilentlyContinue }
if (-not $zips) { Write-Host "Aucun medicalapp-natif*.zip trouve (Telechargements, Bureau ou ce dossier)." -ForegroundColor Red; exit }
$best = $null; $bestV = -1
foreach ($z in $zips) {
    $v = Get-ZipVersion $z.FullName
    Write-Host ("  trouve : {0}  (version {1})" -f $z.FullName, $(if ($v -gt 0) { "natif-$v" } else { "ancienne" }))
    if ($v -gt $bestV -or ($v -eq $bestV -and $z.LastWriteTime -gt $best.LastWriteTime)) { $best = $z; $bestV = $v }
}
if ($bestV -lt 3) { Write-Host "Aucun ZIP en version natif-3 ou plus : telecharge medicalapp-natif-3.zip puis relance. Rien n'a ete modifie." -ForegroundColor Red; exit }
Write-Host "Mise a jour avec : $($best.FullName)  (natif-$bestV)" -ForegroundColor Green

$tmp = Join-Path $env:TEMP ("natif-" + (Get-Date -Format "yyyyMMddHHmmss"))
Expand-Archive -Path $best.FullName -DestinationPath $tmp -Force
$src = $tmp
if (-not (Test-Path (Join-Path $src "maui"))) {
    $sub = Get-ChildItem $tmp -Directory | Where-Object { Test-Path (Join-Path $_.FullName "maui") } | Select-Object -First 1
    if ($sub) { $src = $sub.FullName } else { Write-Host "Le ZIP ne contient pas le dossier maui : arret, rien n'a ete modifie." -ForegroundColor Red; exit }
}

$dst = Join-Path $PSScriptRoot "maui"
if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
Copy-Item (Join-Path $src "maui") $dst -Recurse
$ga = [System.IO.File]::ReadAllText((Join-Path $dst "MedicalAppMobile\Platforms\Android\GoogleAuth.cs"))
$cp = [System.IO.File]::ReadAllText((Join-Path $dst "MedicalAppMobile\MedicalAppMobile.csproj"))
if (-not $ga.Contains("using Android.Gms.Common.Apis;") -or -not $cp.Contains("Xamarin.AndroidX.Fragment.Ktx")) { Write-Host "Verification echouee : les corrections ne sont pas dans le dossier maui. Arret avant envoi." -ForegroundColor Red; exit }
Write-Host "Dossier maui mis a jour et verifie (natif-$bestV)." -ForegroundColor Green
$wf = Join-Path $src ".github\workflows\build.yml"
if (Test-Path $wf) {
    New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot ".github\workflows") | Out-Null
    Copy-Item $wf (Join-Path $PSScriptRoot ".github\workflows\build.yml") -Force
    Write-Host "Compilation GitHub mise a jour." -ForegroundColor Green
}
Remove-Item $tmp -Recurse -Force

& (Join-Path $PSScriptRoot "publier.ps1")
Write-Host "=== fin $scriptName ===" -ForegroundColor Yellow
