# =====================================================================
# MedicalApp Android - envoie ce dossier sur GitHub (site + APK compile automatiquement).
# A relancer apres chaque mise a jour des fichiers du dossier "site".
# =====================================================================
$scriptName = "publier.ps1 (MedicalApp Android)"
Write-Host "=== $scriptName ===" -ForegroundColor Yellow
Set-Location $PSScriptRoot

if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    Write-Host "Git n'est pas installe. Installe 'Git for Windows' (https://git-scm.com/download/win) puis relance ce script." -ForegroundColor Red
    exit
}

$cfg = Join-Path $PSScriptRoot ".nom-github.txt"
$user = if (Test-Path $cfg) { (Get-Content $cfg -Raw).Trim() } else { "" }
if (-not $user) {
    $user = (Read-Host "Ton nom d'utilisateur GitHub").Trim()
    if (-not $user) { Write-Host "Nom vide : arret." -ForegroundColor Red; exit }
    Set-Content -Path $cfg -Value $user -Encoding ASCII
}
$repo = "$user.github.io"
$url = "https://github.com/$user/$repo.git"
Write-Host "Depot : $url"

if (-not (Test-Path (Join-Path $PSScriptRoot ".git"))) { git init -q; git checkout -q -B main }
if (-not (git config user.name)) { git config user.name $user }
if (-not (git config user.email)) { git config user.email "$user@users.noreply.github.com" }
if (-not (Test-Path ".gitignore")) { Set-Content ".gitignore" "android/build/`nandroid/app/build/`nandroid/.gradle/`n*.jks`n.nom-github.txt" -Encoding ASCII }

git add -A
git commit -q -m ("Mise a jour " + (Get-Date -Format "yyyy-MM-dd HH:mm")) 2>$null
if ((git remote) -contains "origin") { git remote set-url origin $url } else { git remote add origin $url }
git push -u origin main
if ($LASTEXITCODE -ne 0) { Write-Host "L'envoi a echoue (voir le message ci-dessus)." -ForegroundColor Red; exit }

Write-Host ""
Write-Host "Envoye. Suivi de la compilation : https://github.com/$user/$repo/actions" -ForegroundColor Green
Write-Host "APK (apres 5 a 10 min) : https://github.com/$user/$repo/releases" -ForegroundColor Green
Write-Host "=== fin $scriptName ===" -ForegroundColor Yellow
