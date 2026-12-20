# Hardened Caddy image for the production candidate (TLS terminator).
#
# The upstream caddy:2.11.9-alpine runtime binary is built with Go 1.27.3 and carries 13 fixed
# HIGH CVEs (busybox/ssl_client, openssl QUIC DoS, klauspost/compress zstd CVE-2026-116591,
# x/net DoS). zstd ("encode zstd gzip" in Caddyfile.prod) and HTTP/3 make those paths
# Internet-reachable, so the binary is rebuilt with the patched Go toolchain and dependencies.
#
# KEEP IN SYNC with apps/landing/Dockerfile: same two stages, same pinned digests and
# --replace versions. Differences: no landing dist, and the upstream default user/entrypoint
# conventions are kept except the user: the image defaults to the non-root 10001:10001 that
# compose.prod.yaml also pins.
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
# Replace the stock Go 1.27.3 binary with the Go 1.27.5 build (root-owned).
COPY --from=caddybuild /out/caddy /usr/bin/caddy
# Upstream conventions kept on purpose: default user root (uid 0), no ENTRYPOINT,
# CMD ["caddy","run","--config","/etc/caddy/Caddyfile","--adapter","caddyfile"],
# WORKDIR /srv, EXPOSE 80 443 443/udp 2019. compose.prod.yaml pins the same runtime user and
# mounts Caddyfile.prod at /etc/caddy/Caddyfile.
EXPOSE 80 443 443/udp 2019
# Defense in depth: the image itself defaults to the same non-root user that compose.prod.yaml
# pins (binding 80/443 needs NET_BIND_SERVICE, which compose adds). /data and /config are
# writable mounts provided by compose (XDG dirs), so no chown of the image filesystem is needed.
USER 10001:10001
