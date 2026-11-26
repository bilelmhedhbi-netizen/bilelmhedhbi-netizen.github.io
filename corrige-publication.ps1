# =====================================================================
# MedicalApp Android - corrige la publication du site sur GitHub Pages
# (remplace .github\workflows\build.yml) puis lance publier.ps1.
# A placer a cote de publier.ps1.
# =====================================================================
$scriptName = "corrige-publication.ps1 (MedicalApp Android)"
Write-Host "=== $scriptName ===" -ForegroundColor Yellow
Set-Location $PSScriptRoot
if (-not (Test-Path (Join-Path $PSScriptRoot "publier.ps1"))) { Write-Host "Place ce script dans le meme dossier que publier.ps1, puis relance-le." -ForegroundColor Red; exit }
$wf = Join-Path $PSScriptRoot ".github\workflows\build.yml"
if ((Test-Path $wf) -and ((Get-Content $wf -Raw).Contains("artifact.tar"))) { Write-Host "Correction deja appliquee : envoi seulement." -ForegroundColor DarkYellow }
else {
$content = @'
# Publie le site (PWA) sur GitHub Pages puis compile l'APK Android signe.
# Declenche a chaque envoi (push) et a la demande (onglet Actions > "Run workflow").
name: MedicalApp Android

on:
  push:
    branches: [main]
  workflow_dispatch:

permissions:
  contents: write
  pages: write
  id-token: write

concurrency:
  group: medicalapp
  cancel-in-progress: false

jobs:
  site:
    runs-on: ubuntu-latest
    environment:
      name: github-pages
      url: ${{ steps.deploy.outputs.page_url }}
    steps:
      - uses: actions/checkout@v4
      - uses: actions/configure-pages@v5
      # Archive du site (y compris .well-known, necessaire au plein ecran de l'appli Android)
      - name: Archive du site
        run: tar --dereference --hard-dereference --directory site -cvf "$RUNNER_TEMP/artifact.tar" .
      - uses: actions/upload-artifact@v4
        with:
          name: github-pages
          path: ${{ runner.temp }}/artifact.tar
          retention-days: 1
          if-no-files-found: error
      - id: deploy
        uses: actions/deploy-pages@v4

  apk:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - uses: actions/setup-java@v4
        with:
          distribution: temurin
          java-version: '17'

      - uses: gradle/actions/setup-gradle@v4
        with:
          gradle-version: '8.9'

      - name: Adresse du site et cle de signature
        env:
          KS: ${{ secrets.ANDROID_KEYSTORE }}
        run: |
          if [ -z "$KS" ]; then echo "::error::Secret ANDROID_KEYSTORE absent (voir LISEZ-MOI)"; exit 1; fi
          echo "$KS" | base64 -d > "$RUNNER_TEMP/medicalapp.jks"
          owner=$(echo "${{ github.repository_owner }}" | tr '[:upper:]' '[:lower:]')
          repo=$(echo "${{ github.event.repository.name }}" | tr '[:upper:]' '[:lower:]')
          if [ "$repo" = "$owner.github.io" ]; then url="https://$owner.github.io/"; else url="https://$owner.github.io/${{ github.event.repository.name }}/"; fi
          echo "SITE_URL=$url" >> "$GITHUB_ENV"
          echo "KEYSTORE_PATH=$RUNNER_TEMP/medicalapp.jks" >> "$GITHUB_ENV"
          echo "VERSION_CODE=${{ github.run_number }}" >> "$GITHUB_ENV"
          echo "Adresse de l'application : $url"

      - name: Compilation de l'APK
        working-directory: android
        run: gradle assembleRelease --no-daemon --stacktrace

      - name: Publication (onglet Releases)
        env:
          GH_TOKEN: ${{ github.token }}
        run: |
          cp android/app/build/outputs/apk/release/app-release.apk MedicalApp.apk
          gh release create "v1.${{ github.run_number }}" MedicalApp.apk \
            --repo "${{ github.repository }}" \
            --title "MedicalApp Android 1.${{ github.run_number }}" \
            --notes "Telecharger MedicalApp.apk sur le telephone puis l'ouvrir pour l'installer. Adresse : ${{ env.SITE_URL }}"

      - uses: actions/upload-artifact@v4
        with:
          name: MedicalApp-apk
          path: MedicalApp.apk
'@
New-Item -ItemType Directory -Force -Path (Split-Path $wf) | Out-Null
[System.IO.File]::WriteAllText($wf, ($content -replace "`r`n", "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Host "build.yml corrige." -ForegroundColor Green
}
& (Join-Path $PSScriptRoot "publier.ps1")
Write-Host "=== fin $scriptName ===" -ForegroundColor Yellow
