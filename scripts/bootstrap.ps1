# Requires PowerShell 7, Git and uv. Run from any directory.
$ErrorActionPreference = 'Stop'
# Native non-zero exits are handled explicitly through $LASTEXITCODE (the informational status step exits 1).
$PSNativeCommandUseErrorActionPreference = $false
Set-Location (Split-Path $PSScriptRoot -Parent)
function Invoke-Checked([string]$Command, [string[]]$Arguments) {
  & $Command @Arguments
  if ($LASTEXITCODE -ne 0) { throw "$Command failed: $LASTEXITCODE" }
}
# Pinned Spec Kit release. Bump both values together: the release for version comparisons and the
# immutable commit of that (annotated) tag for the source. Resolve a tag with:
#   gh api repos/github/spec-kit/git/ref/tags/<tag>   ->   gh api repos/github/spec-kit/git/tags/<object sha>
$specKitVersion = 'v1.5.1'
$specKitCommit = '76b80b5f439b7413978c2b28c752a09f92918b3e'
$specKitRelease = $specKitVersion.TrimStart('v')
$specKitSource = "git+https://github.com/github/spec-kit.git@$specKitCommit"
function Specify([string[]]$Arguments) {
  Invoke-Checked uv (@('tool', 'run', '--from', $specKitSource, 'specify') + $Arguments)
}
# Spec Kit records SHA-256 over LF content in .specify/integrations/<key>.manifest.json and reports
# every file whose bytes differ as modified. Emit one line per real problem; files that differ only
# by CRLF line endings are counted in $crlfOnly (a Windows checkout artefact, not a content change).
function Get-ManagedFileMismatch([string[]]$Keys) {
  foreach ($key in @('speckit') + $Keys) {
    $manifestPath = ".specify/integrations/$key.manifest.json"
    if (-not (Test-Path $manifestPath)) { "$manifestPath is missing"; continue }
    $manifest = Get-Content -Raw $manifestPath | ConvertFrom-Json
    if ($manifest.version -ne $specKitRelease) { "$manifestPath records version $($manifest.version)" }
    foreach ($entry in $manifest.files.PSObject.Properties) {
      if (-not (Test-Path -LiteralPath $entry.Name)) { "$($entry.Name) is missing"; continue }
      $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $entry.Name).Path)
      $raw = [BitConverter]::ToString([Security.Cryptography.SHA256]::HashData($bytes)).Replace('-', '').ToLowerInvariant()
      if ($raw -eq $entry.Value) { continue }
      $lf = [Collections.Generic.List[byte]]::new($bytes.Length)
      for ($i = 0; $i -lt $bytes.Length; $i++) {
        if ($bytes[$i] -eq 13 -and $i + 1 -lt $bytes.Length -and $bytes[$i + 1] -eq 10) { continue }
        $lf.Add($bytes[$i])
      }
      $hash = [BitConverter]::ToString([Security.Cryptography.SHA256]::HashData($lf.ToArray())).Replace('-', '').ToLowerInvariant()
      if ($hash -eq $entry.Value) { $script:crlfOnly++; continue }
      "$($entry.Name) differs from $manifestPath"
    }
  }
}
Get-Command uv -ErrorAction Stop | Out-Null
Invoke-Checked uv @('tool', 'install', '--from', $specKitSource, 'specify-cli')
$statePath = '.specify/integration.json'
$constitution = '.specify/memory/constitution.md'
$saved = if (Test-Path $constitution) { [IO.File]::ReadAllBytes((Resolve-Path $constitution)) } else { $null }
if ($null -eq $saved -and (Test-Path $statePath)) { Write-Warning "$constitution is missing although $statePath exists; no constitution will be restored." }
try {
  $state = $null
  if (Test-Path $statePath) {
    try { $state = Get-Content -Raw $statePath | ConvertFrom-Json }
    catch { throw "$statePath is not valid JSON; fix or remove it, then rerun. $($_.Exception.Message)" }
  }
  $skew = [bool]($state -and $state.version -ne $specKitRelease)
  if (-not $state) {
    Invoke-Checked uv @('tool', 'run', '--from', $specKitSource, 'specify', 'init', '--here', '--force', '--non-interactive', '--integration', 'copilot', '--script', 'ps')
  } elseif ($skew) {
    Write-Host "Spec Kit version skew: the project records '$($state.version)' but $specKitVersion is pinned. Refreshing all managed files."
    # `integration install` never refreshes an installed integration. `integration upgrade --force`
    # rewrites that integration's files; the default integration also refreshes the shared Spec Kit files.
    foreach ($key in @($state.installed_integrations | Where-Object { $_ })) {
      Specify @('integration', 'upgrade', "$key", '--force', '--script', 'ps')
    }
  }
  # Copilot is not declared multi-install safe; --force allows the second integration (distinct skill directories).
  Specify @('integration', 'install', 'copilot', '--force')
  Specify @('integration', 'install', 'codex', '--force')
  $after = Get-Content -Raw $statePath | ConvertFrom-Json
  $script:crlfOnly = 0
  $mismatches = @(Get-ManagedFileMismatch @($after.installed_integrations | Where-Object { $_ }))
  if ($after.version -ne $specKitRelease) { $mismatches = @("$statePath records version $($after.version)") + $mismatches }
  if ($skew -and $mismatches) {
    throw "Managed files still differ from $specKitVersion after the refresh: $(($mismatches | Select-Object -First 10) -join '; '). Inspect 'specify integration status' and rerun 'specify integration upgrade <key> --force' manually."
  }
  if ($mismatches) {
    Write-Warning "$($mismatches.Count) managed file(s) differ from the $specKitVersion manifests: $(($mismatches | Select-Object -First 10) -join '; ')"
  } elseif ($script:crlfOnly) {
    Write-Warning "$($script:crlfOnly) managed file(s) have CRLF line endings; 'specify integration status' reports them as modified until the checkout is refreshed with LF (see .gitattributes)."
  } else {
    Write-Host "Managed files match the $specKitVersion manifests."
  }
} finally {
  if ($null -ne $saved) { [IO.File]::WriteAllBytes((Join-Path (Get-Location) $constitution), $saved) }
}
Write-Host 'Review git diff; verify Spec Kit skills in Copilot/Codex. See T001.'
# Informational only: exit code 1 is expected while copilot is not declared multi-install safe.
Write-Host "`n--- specify integration status (informational) ---"
& uv tool run --from $specKitSource specify integration status
Write-Host "--- end of status (exit code $LASTEXITCODE is ignored) ---"

& (Join-Path $PSScriptRoot 'install-commit-gate.ps1')
