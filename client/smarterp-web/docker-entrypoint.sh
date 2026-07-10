#!/bin/sh
# =============================================================================
# Writes /assets/config.js from the environment, before nginx starts.
#
# Dropped into /docker-entrypoint.d/, which the stock nginx image executes on boot.
#
# Why not bake the API URL into the Angular bundle at build time? Because then the image
# built for dev is not the image shipped to production, and whatever you tested is not
# whatever you deployed. One artefact, configured at run time.
# =============================================================================
set -eu

CONFIG_PATH="/usr/share/nginx/html/assets/config.js"

# Defaults match docker-compose. Override with -e API_BASE_URL=... in any environment.
API_BASE_URL="${API_BASE_URL:-http://localhost:5000}"
ENVIRONMENT_NAME="${ENVIRONMENT_NAME:-Development}"

mkdir -p "$(dirname "$CONFIG_PATH")"

cat > "$CONFIG_PATH" <<EOF
// Generated at container start. Do not edit; do not commit.
window.__SMARTERP_CONFIG__ = {
  apiBaseUrl: "${API_BASE_URL}",
  environment: "${ENVIRONMENT_NAME}"
};
EOF

echo "[smarterp] wrote ${CONFIG_PATH} -> apiBaseUrl=${API_BASE_URL} environment=${ENVIRONMENT_NAME}"
