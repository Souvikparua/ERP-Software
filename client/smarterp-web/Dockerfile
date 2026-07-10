# =============================================================================
# SmartERP web client - Angular 20 built to static files, served by nginx.
# Built from the repository root:  docker build -f client/smarterp-web/Dockerfile .
# =============================================================================

# ---- Stage 1: dependencies --------------------------------------------------
# package.json + lockfile only, so `npm ci` re-runs when dependencies change and not
# when a component does.
FROM node:22.20-alpine AS deps
WORKDIR /src

COPY client/smarterp-web/package.json client/smarterp-web/package-lock.json ./

# `npm ci` not `npm install`: it installs exactly the lockfile, and fails if package.json
# and the lockfile disagree. `npm install` would silently resolve a newer Angular patch -
# which is the mechanism by which a floor of ^20.3.26 quietly becomes something else.
RUN npm ci --no-audit --no-fund

# ---- Stage 2: build ---------------------------------------------------------
FROM deps AS build
WORKDIR /src
COPY client/smarterp-web/ ./

RUN npm run build:prod

# ---- Stage 3: serve ---------------------------------------------------------
FROM nginx:1.27-alpine AS final

RUN apk add --no-cache curl

COPY client/smarterp-web/nginx/default.conf        /etc/nginx/conf.d/default.conf
COPY client/smarterp-web/nginx/security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY --from=build /src/dist/smarterp-web/browser /usr/share/nginx/html

# Runtime configuration. The API base URL is NOT baked into the bundle: one image must be
# promotable from dev to staging to production unchanged, or you are testing a different
# artefact than you ship. entrypoint.sh writes /assets/config.js from the environment on
# every container start, and index.html loads it before the Angular bundle.
COPY client/smarterp-web/docker-entrypoint.sh /docker-entrypoint.d/40-smarterp-config.sh
RUN chmod +x /docker-entrypoint.d/40-smarterp-config.sh

EXPOSE 8080

HEALTHCHECK --interval=15s --timeout=5s --start-period=10s --retries=3 \
    CMD curl --fail --silent http://localhost:8080/healthz || exit 1

# nginx:alpine already runs its master as root and workers as nginx. The stock entrypoint
# handles /docker-entrypoint.d/*, so we keep it.
