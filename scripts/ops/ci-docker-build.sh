#!/usr/bin/env bash
# CI helper: build every Dockerfile in the repository (no push) and verify non-root runtime users.
# Tags are fixed for the Trivy steps in .github/workflows/ci.yml.
set -euo pipefail

mapfile -t dockerfiles < <(find . -name Dockerfile \
  -not -path '*/obj/*' -not -path '*/bin/*' -not -path '*/node_modules/*' \
  -not -path '*/.git/*' -not -path '*/.terraform/*' | sort)

if [[ ${#dockerfiles[@]} -eq 0 ]]; then
  echo "No Dockerfiles found" >&2
  exit 1
fi

printf 'Dockerfiles (%d):\n' "${#dockerfiles[@]}"
printf '  %s\n' "${dockerfiles[@]}"

cache_args=()
if [[ "${GITHUB_ACTIONS:-}" == "true" ]]; then
  cache_args=(--cache-from type=gha --cache-to type=gha,mode=max)
fi

for file in "${dockerfiles[@]}"; do
  # .NET Dockerfiles use the repo root because Directory.Build.props and
  # Directory.Packages.props live there; app Dockerfiles keep their own context.
  case "$file" in
    ./src/*) context="." ;;
    *) context="$(dirname "$file")" ;;
  esac
  case "$context" in
    ./src/DuoVita.Api) tag="duovita-api:ci" ;;
    ./src/DuoVita.Worker) tag="duovita-worker:ci" ;;
    .) case "$file" in
         ./src/DuoVita.Api/Dockerfile) tag="duovita-api:ci" ;;
         ./src/DuoVita.Worker/Dockerfile) tag="duovita-worker:ci" ;;
         *) tag="duovita-$(printf '%s' "$file" | sed 's#[./]#-#g'):ci" ;;
       esac
       ;;
    *) tag="duovita-$(printf '%s' "$context" | sed 's#[./]#-#g'):ci" ;;
  esac
  echo "==> Building $tag from $file (context $context)"
  docker buildx build --load "${cache_args[@]}" --tag "$tag" --file "$file" "$context"

  # Non-root check: only for images that contain the id utility (skips distroless/static images).
  if docker run --rm --entrypoint sh "$tag" -c 'command -v id >/dev/null 2>&1' >/dev/null 2>&1; then
    uid="$(docker run --rm --entrypoint id "$tag" -u)"
    echo "    runtime uid: $uid"
    if [[ "$uid" == "0" ]]; then
      echo "ERROR: $tag runs as root" >&2
      exit 1
    fi
  else
    echo "    non-root check skipped (no id utility in image)"
  fi
done

echo "Built images:"
docker image ls --format '{{.Repository}}:{{.Tag}}' | grep '^duovita-' || true