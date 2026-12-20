# Requires PowerShell 7, Git and uv. Run from any directory.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
function Invoke-Checked([string]$Command, [string[]]$Arguments) {
  & $Command @Arguments
  if ($LASTEXITCODE -ne 0) { throw "$Command failed: $LASTEXITCODE" }
}
Get-Command uv -ErrorAction Stop | Out-Null
Invoke-Checked uv @('tool','install','--from','git+https://github.com/github/spec-kit.git@v1.5.1','specify-cli')
$constitution = '.specify/memory/constitution.md'
$saved = [IO.File]::ReadAllBytes((Resolve-Path $constitution))
try {
  if (-not (Test-Path '.specify/integration.json')) {
    Invoke-Checked uv @('tool','run','--from','git+https://github.com/github/spec-kit.git@v1.5.1','specify','init','--here','--force','--non-interactive','--integration','copilot','--script','ps')
  }
  # Both integrations use distinct skill directories. Copilot is not declared multi-install safe in v1.5.1.
  Invoke-Checked uv @('tool','run','--from','git+https://github.com/github/spec-kit.git@v1.5.1','specify','integration','install','copilot','--force')
  Invoke-Checked uv @('tool','run','--from','git+https://github.com/github/spec-kit.git@v1.5.1','specify','integration','install','codex','--force')
} finally {
  [IO.File]::WriteAllBytes((Join-Path (Get-Location) $constitution), $saved)
}
Write-Host 'Review git diff; verify Spec Kit skills in Copilot/Codex. See T001.'

& (Join-Path $PSScriptRoot 'install-commit-gate.ps1')
