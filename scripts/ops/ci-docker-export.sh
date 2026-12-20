#!/usr/bin/env bash
# Export the CI-built candidate images as immutable artifacts WITHOUT a registry (FR-005 owner
# decision 2026-12-20): one gzip'd `docker save` tarball per fixed tag, a verified SHA256SUMS and
# images.lock.json (tag, image ID, repo digests, tarball, sha256, size, source revision, Docker
# engine/arch, archive format) under build/images/ (gitignored). Runs in ci.yml `docker-build`
# after the Trivy scans so only scanned images are published; `prod-drill` downloads, verifies and
# loads them. The same artifacts are what an operator transfers to a host (infra/README.md).
#
# Archive formats: Docker Engine >= 25 emits an OCI layout (oci-layout + index.json) with the
# containerd image store; such archives load only on Engine >= 25. The legacy Docker archive
# (manifest.json at the root, no oci-layout) loads everywhere. The detected format is recorded per
# image; the exporter does not convert archives.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT"
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' ;;   # container paths must reach docker.exe unchanged
esac

OUT="${IMAGES_OUT_DIR:-build/images}"
fail() { echo "ERROR: $*" >&2; exit 1; }

# Fixed tags of scripts/ops/ci-docker-build.sh and the Dockerfiles that produce them (same skip rule:
# a missing Dockerfile means the image is optional and is skipped; a present Dockerfile without the
# built image is an error).
tags=(duovita-api:ci duovita-worker:ci duovita-migrations:ci duovita-landing:ci duovita-caddy:ci)
dockerfiles=(src/DuoVita.Api/Dockerfile src/DuoVita.Worker/Dockerfile src/DuoVita.Migrations/Dockerfile apps/landing/Dockerfile infra/caddy/Dockerfile)
safe='^[A-Za-z0-9._:/@+-]+$'   # every value written to JSON must be quote/backslash free

revision="unknown"
if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then revision="$(git rev-parse HEAD)"; fi
engine="$(docker version --format '{{.Server.Version}}')"
server_os="$(docker version --format '{{.Server.Os}}')"
server_arch="$(docker version --format '{{.Server.Arch}}')"
exported_at="$(date -u +%FT%TZ)"

# Guard the rm -rf below: only the documented output location may be wiped (or a path that does not exist).
case "$OUT" in
  build/images|*/build/images) ;;
  *) [[ ! -e "$OUT" ]] || fail "refusing to remove '$OUT': IMAGES_OUT_DIR must end with /build/images" ;;
esac

rm -rf "$OUT"
mkdir -p "$OUT"
: > "$OUT/SHA256SUMS"

echo "==> Exporting immutable image artifacts to $OUT/ (engine $engine, $server_os/$server_arch, revision $revision)"
lock="$OUT/images.lock.json"
{
  echo '{'
  echo "  \"generatedAt\": \"$exported_at\","
  echo "  \"sourceRevision\": \"$revision\","
  echo "  \"dockerEngine\": { \"version\": \"$engine\", \"os\": \"$server_os\", \"arch\": \"$server_arch\" },"
  echo "  \"note\": \"OCI-layout archives (oci-layout + index.json) load on Docker Engine >= 25; legacy docker archives (manifest.json) load everywhere. Transfer: sha256sum -c SHA256SUMS, then gunzip -c <tarball> | docker load.\","
  echo '  "images": ['
} > "$lock"
first=1
summary=()
for i in "${!tags[@]}"; do
  tag="${tags[$i]}"
  df="${dockerfiles[$i]}"
  if [[ ! -f "$df" ]]; then
    echo "SKIP $tag (no $df; optional image not built)"
    summary+=("SKIP  $tag  (no $df)")
    continue
  fi
  docker image inspect "$tag" >/dev/null 2>&1 || fail "$tag is not built although $df exists; run scripts/ops/ci-docker-build.sh first"
  name="${tag%%:*}"
  tarball="$name-ci.tar.gz"
  echo "==> docker save $tag | gzip > $OUT/$tarball"
  docker save "$tag" | gzip > "$OUT/$tarball"
  gzip -t "$OUT/$tarball"
  sha="$(sha256sum "$OUT/$tarball" | cut -d' ' -f1)"
  echo "$sha  $tarball" >> "$OUT/SHA256SUMS"
  size="$(wc -c < "$OUT/$tarball" | tr -d ' ')"
  image_id="$(docker image inspect --format '{{.Id}}' "$tag")"
  img_os="$(docker image inspect --format '{{.Os}}' "$tag")"
  img_arch="$(docker image inspect --format '{{.Architecture}}' "$tag")"
  digests="" digest_key="repoDigests" digest_total=0 digest_mirrored=0
  while read -r d; do
    [[ -n "$d" ]] || continue
    [[ "$d" =~ $safe ]] || fail "unexpected repo digest characters: $d"
    digest_total=$((digest_total + 1))
    [[ "${d##*@}" == "$image_id" ]] && digest_mirrored=$((digest_mirrored + 1))
    digests="${digests}${digests:+, }\"$d\""
  done < <(docker image inspect --format '{{range .RepoDigests}}{{println .}}{{end}}' "$tag" | tr -d '\r')
  # Under the containerd image store a locally built image reports a RepoDigest that merely mirrors its
  # local image ID; it is NOT a pullable registry digest. Record such values as localRepoDigests so
  # nobody pastes them into .env.prod as if a registry served them.
  # digestSource is an honest label for the digest list: "local" = RepoDigests merely mirror the local
  # image ID (not pullable), "registry" = real registry digests, "none" = no digests.
  if [[ "$digest_total" -gt 0 && "$digest_mirrored" -eq "$digest_total" ]]; then digest_key="localRepoDigests"; digest_source="local"
  elif [[ "$digest_total" -gt 0 ]]; then digest_source="registry"
  else digest_source="none"; fi
  # Archive format: OCI layout (oci-layout + index.json) or legacy Docker archive (manifest.json).
  tar -tzf "$OUT/$tarball" > "$OUT/.list" || fail "cannot list $tarball"
  if grep -qx 'oci-layout' "$OUT/.list" && grep -qx 'index.json' "$OUT/.list"; then format="oci-layout"
  elif grep -qx 'manifest.json' "$OUT/.list"; then format="docker-archive"
  else format="unknown"; fi
  rm -f "$OUT/.list"
  [[ "$format" != "unknown" ]] || fail "$tarball has neither an OCI layout nor a manifest.json; refusing to record an undocumented archive format"
  for v in "$tag" "$image_id" "$tarball" "$sha" "$img_os" "$img_arch" "$df" "$engine" "$server_os" "$server_arch" "$revision"; do
    [[ "$v" =~ $safe ]] || fail "value with characters outside $safe cannot be written to JSON: $v"
  done
  {
    [[ "$first" == 1 ]] || echo ','
    first=0
    echo "    {"
    echo "      \"tag\": \"$tag\","
    echo "      \"imageId\": \"$image_id\","
    echo "      \"$digest_key\": [$digests],"
    echo "      \"digestSource\": \"$digest_source\","
    echo "      \"os\": \"$img_os\","
    echo "      \"architecture\": \"$img_arch\","
    echo "      \"tarball\": \"$tarball\","
    echo "      \"sha256\": \"$sha\","
    echo "      \"sizeBytes\": $size,"
    echo "      \"archiveFormat\": \"$format\","
    echo "      \"dockerfile\": \"$df\""
    echo "    }"
  } >> "$lock"
  summary+=("EXPORT $tag  $size bytes  $format  sha256=$sha  imageId=$image_id")
done
# The pinned PostgreSQL image (same digest ref in compose.prod.yaml, infra/env.prod.example and
# scripts/ops/prod-drill.sh) is pulled by digest on every host and is NOT exported as a tarball, but
# deploy.sh's IMAGES_LOCK needs a lock entry for every image variable, so it is recorded when present
# locally. digestSource "pulled": the ref's digest is among RepoDigests (a registry pull by digest).
POSTGRES_IMAGE="${POSTGRES_IMAGE:-postgres:17.12-alpine@sha256:84962f84a57fd2e6333de040999ad81cb6497e10bbf428579955fec06c5db325}"
if docker image inspect "$POSTGRES_IMAGE" >/dev/null 2>&1; then
  [[ "$POSTGRES_IMAGE" =~ $safe ]] || fail "unexpected PostgreSQL image ref characters: $POSTGRES_IMAGE"
  pg_id="$(docker image inspect --format '{{.Id}}' "$POSTGRES_IMAGE")"
  pg_os="$(docker image inspect --format '{{.Os}}' "$POSTGRES_IMAGE")"
  pg_arch="$(docker image inspect --format '{{.Architecture}}' "$POSTGRES_IMAGE")"
  pg_digest="${POSTGRES_IMAGE#*@}"
  pg_digests=""; pg_total=0; pg_mirrored=0; pg_pulled=0
  while read -r d; do
    [[ -n "$d" ]] || continue
    [[ "$d" =~ $safe ]] || fail "unexpected repo digest characters: $d"
    pg_total=$((pg_total + 1))
    [[ "$d" == *"@$pg_digest" ]] && pg_pulled=1
    [[ "${d##*@}" == "$pg_id" ]] && pg_mirrored=$((pg_mirrored + 1))
    pg_digests="${pg_digests}${pg_digests:+, }\"$d\""
  done < <(docker image inspect --format '{{range .RepoDigests}}{{println .}}{{end}}' "$POSTGRES_IMAGE" | tr -d '\r')
  pg_key="repoDigests"
  if [[ "$pg_pulled" == 1 ]]; then pg_source="pulled"
  elif [[ "$pg_total" -eq 0 ]]; then pg_source="none"
  elif [[ "$pg_mirrored" -eq "$pg_total" ]]; then pg_key="localRepoDigests"; pg_source="local"
  else pg_source="registry"; fi
  {
    [[ "$first" == 1 ]] || echo ','
    first=0
    echo "    {"
    echo "      \"tag\": \"$POSTGRES_IMAGE\","
    echo "      \"imageId\": \"$pg_id\","
    echo "      \"$pg_key\": [$pg_digests],"
    echo "      \"digestSource\": \"$pg_source\","
    echo "      \"os\": \"$pg_os\","
    echo "      \"architecture\": \"$pg_arch\","
    echo "      \"tarball\": null,"
    echo "      \"note\": \"pinned PostgreSQL image: pulled by this digest on the host, not exported (no tarball)\""
    echo "    }"
  } >> "$lock"
  summary+=("LOCK   $POSTGRES_IMAGE  imageId=$pg_id  (pinned PostgreSQL; $pg_source digest, no tarball)")
else
  summary+=("SKIP   $POSTGRES_IMAGE  (not present locally; a host-side IMAGES_LOCK needs its entry)")
fi
echo '  ]' >> "$lock"
echo '}' >> "$lock"

for tool in python3 python jq; do
  if command -v "$tool" >/dev/null 2>&1; then
    case "$tool" in jq) jq . "$lock" >/dev/null ;; *) "$tool" -m json.tool "$lock" >/dev/null ;; esac
    echo "images.lock.json validated with $tool"
    break
  fi
done

echo "==> Verifying SHA256SUMS"
(cd "$OUT" && sha256sum -c SHA256SUMS)
echo "==> Summary"
for line in "${summary[@]}"; do echo "  $line"; done
echo "  SHA256SUMS and images.lock.json: $OUT/"
echo "EXPORT PASS: $(grep -c '  ' "$OUT/SHA256SUMS") tarball(s)"
