# =====================================================================
# MedicalApp natif - correctif 1 : espace de noms de "Scope" (Android.Gms.Common.Apis) dans GoogleAuth.cs,
# puis envoi sur GitHub (publier.ps1). A placer a cote de publier.ps1.
# =====================================================================
$scriptName = "natif-correctif-1.ps1"
Write-Host "=== $scriptName ===" -ForegroundColor Yellow
Set-Location $PSScriptRoot
$f = Join-Path $PSScriptRoot "maui\MedicalAppMobile\Platforms\Android\GoogleAuth.cs"
if (-not (Test-Path $f)) { Write-Host "Fichier introuvable : $f. Lance d'abord maj-natif.ps1." -ForegroundColor Red; exit }
$t = [System.IO.File]::ReadAllText($f)
if ($t.Contains("using Android.Gms.Common.Apis;")) { Write-Host "Correctif deja applique." -ForegroundColor DarkYellow }
elseif (([regex]::Matches($t, "using Android\.Gms\.Common\.Api;")).Count -eq 1) {
    $t = $t.Replace("using Android.Gms.Common.Api;", "using Android.Gms.Common.Apis;")
    [System.IO.File]::WriteAllText($f, $t, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "GoogleAuth.cs corrige." -ForegroundColor Green
}
else { Write-Host "Passage introuvable dans GoogleAuth.cs : aucun fichier modifie." -ForegroundColor Red; exit }
& (Join-Path $PSScriptRoot "publier.ps1")
Write-Host "=== fin $scriptName ===" -ForegroundColor Yellow
