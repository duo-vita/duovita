# syntax=docker/dockerfile:1
# Build context is the repository root (pnpm workspace + root lockfile + root .npmrc).
FROM node:26.13.0-alpine AS build
WORKDIR /source
RUN npm install --global pnpm@10.34.10

COPY package.json pnpm-lock.yaml pnpm-workspace.yaml .npmrc ./
COPY apps/admin/package.json apps/admin/
COPY apps/client/package.json apps/client/
COPY apps/landing/package.json apps/landing/
COPY packages/api-client/package.json packages/api-client/
COPY packages/ui/package.json packages/ui/
RUN pnpm install --frozen-lockfile --filter @duovita/landing...

COPY apps/landing/ apps/landing/
RUN pnpm --filter @duovita/landing build

FROM caddy:2.10.2-alpine AS final
COPY --from=build --chown=10001:10001 /source/apps/landing/dist /srv
COPY --chown=10001:10001 infra/Caddyfile /etc/caddy/Caddyfile
RUN mkdir -p /data /config && chown -R 10001:10001 /data /config
USER 10001:10001
EXPOSE 80
