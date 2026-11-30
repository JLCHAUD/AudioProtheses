<#
.SYNOPSIS
  Crée un bac à sable pour une tâche : un worktree Git + une branche agent/<nom>.
.EXAMPLE
  scripts\New-Task.ps1 moteur-rentabilite
  → ..\<projet>-wt\moteur-rentabilite  sur la branche agent/moteur-rentabilite
#>
param(
  [Parameter(Mandatory = $true)][string]$Name,
  [string]$Base = "main"
)
$ErrorActionPreference = "Stop"

$root = (git rev-parse --show-toplevel).Trim()
if (-not $root) { throw "Pas dans un dépôt Git." }
$projet = Split-Path $root -Leaf
$wtRoot = Join-Path (Split-Path $root -Parent) "$projet-wt"
$dest = Join-Path $wtRoot $Name
$branch = "agent/$Name"

if (Test-Path $dest) { throw "Le worktree existe déjà : $dest" }
New-Item -ItemType Directory -Force -Path $wtRoot | Out-Null

git worktree add $dest -b $branch $Base
if ($LASTEXITCODE -ne 0) { throw "git worktree add a échoué." }

# Fichiers ignorés par Git mais nécessaires pour que verify.ps1 passe dans le worktree
foreach ($f in @(".env", ".env.local")) {
  $src = Join-Path $root $f
  if (Test-Path $src) { Copy-Item $src (Join-Path $dest $f) }
}
# Dépendances : installation propre dans le worktree (Turbopack refuse une jonction
# vers le node_modules du dépôt principal — testé le 18/09, soir 3).
if (Test-Path (Join-Path $dest "package-lock.json")) {
  Push-Location $dest
  Write-Host "npm ci (1 à 2 min)..." -ForegroundColor Cyan
  npm ci --prefer-offline --no-audit --no-fund
  if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ci a échoué dans le worktree." }
  Pop-Location
}

Write-Host ""
Write-Host "Worktree prêt : $dest" -ForegroundColor Green
Write-Host "Branche       : $branch"
Write-Host "Lancer        : cd `"$dest`" ; claude"
Write-Host "Après fusion  : git worktree remove --force `"$dest`" ; git branch -d $branch"
