# Build context is the repository root (pnpm workspace + root lockfile + root .npmrc).
# The image serves the landing site at / and the web client at /app/ (test stand, infra/test).
# Base images are digest-pinned; update both tag and digest together.
FROM node:26.15.1-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build
WORKDIR /source
RUN npm install --global pnpm@10.34.10

COPY package.json pnpm-lock.yaml pnpm-workspace.yaml .npmrc ./
COPY apps/admin/package.json apps/admin/
COPY apps/client/package.json apps/client/
COPY apps/landing/package.json apps/landing/
COPY packages/api-client/package.json packages/api-client/
COPY packages/ui/package.json packages/ui/
# Landing plus the client with its workspace dependencies (@duovita/api-client, @duovita/ui).
RUN pnpm install --frozen-lockfile --filter @duovita/landing... --filter @duovita/client...

COPY apps/landing/ apps/landing/
RUN pnpm --filter @duovita/landing build

# Web client for the shared-host test stand, built under the /app/ base path (VITE_BASE_PATH, see
# apps/client/vite.config.ts); the workspace packages are consumed from source. The default build
# (base /) used by the native shells is unchanged.
COPY apps/client/ apps/client/
COPY packages/api-client/ packages/api-client/
COPY packages/ui/ packages/ui/
RUN VITE_BASE_PATH=/app/ pnpm --filter @duovita/client build

# Rebuild Caddy v2.11.9 from the exact upstream tag with the official builder image (Go 1.27.5,
# xcaddy v0.4.7): the published 2.11.9 runtime binary is built with Go 1.27.3 and fails the
# Trivy HIGH gate (Go stdlib CVEs fixed in Go 1.27.5).
FROM caddy:2.11.9-builder-alpine@sha256:9b3b78b3c3217d80a9c3b1ed0bef225f88a08b13b6ab49d2acb9c25236ce2d8b AS caddybuild
# The exact v2.11.9 tag pins golang.org/x/net v0.60.0 and github.com/klauspost/compress v1.20.1,
# which carry HIGH CVEs; replace them with pinned fixed versions (verified by GOSUMDB).
RUN mkdir -p /out && CGO_ENABLED=0 xcaddy build v2.11.9 \
    --replace golang.org/x/net=golang.org/x/net@v0.64.0 \
    --replace github.com/klauspost/compress=github.com/klauspost/compress@v1.20.2 \
    --output /out/caddy

FROM caddy:2.11.9-alpine@sha256:003a97808e781aa9f7e75cc2f43d34d461099031faf5e20faefb9f61126836f0 AS final
# Apply Alpine security fixes (busybox, busybox-binsh, ssl_client, c-ares, curl, ca-certificates, mailcap).
RUN apk upgrade --no-cache
# Replace the stock Go 1.27.3 binary with the Go 1.27.5 build (root-owned, not writable by 10001).
COPY --from=caddybuild /out/caddy /usr/bin/caddy
COPY --from=build --chown=10001:10001 /source/apps/landing/dist /srv
COPY --from=build --chown=10001:10001 /source/apps/client/dist /srv-app
COPY --chown=10001:10001 infra/Caddyfile /etc/caddy/Caddyfile
RUN mkdir -p /data /config && chown -R 10001:10001 /data /config
USER 10001:10001
EXPOSE 80
