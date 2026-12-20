# Run from any directory. Do not silently replace an existing hooks configuration.
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
  $existing = git config --get core.hooksPath
  if ($LASTEXITCODE -eq 0 -and $existing -ne '.githooks') {
    throw "Existing core.hooksPath '$existing'; integrate the DuoVita gate manually."
  }
  $defaultHook = git rev-parse --git-path hooks/pre-commit
  if ((Test-Path $defaultHook) -and $existing -ne '.githooks') {
    throw "Existing pre-commit hook '$defaultHook'; integrate manually."
  }
  git config --local core.hooksPath .githooks
  if ($LASTEXITCODE -ne 0) { throw 'Could not configure hooks' }
  Write-Host 'DuoVita local engineering acceptance gate installed.'
} finally { Pop-Location }
