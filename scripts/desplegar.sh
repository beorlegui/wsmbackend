#!/usr/bin/env bash
set -euo pipefail

VERSION="${VERSION:-$(git rev-parse --short HEAD)}"
PUERTO_GATEWAY="${PUERTO_GATEWAY:-5000}"
: "${SQLSERVER_PASSWORD:?falta SQLSERVER_PASSWORD}"
: "${JWT_SECRET:?falta JWT_SECRET}"
export VERSION PUERTO_GATEWAY SQLSERVER_PASSWORD JWT_SECRET

COMPOSE=(docker compose -p wsmbackend)

"${COMPOSE[@]}" build
"${COMPOSE[@]}" up -d --remove-orphans --wait --wait-timeout 300

for ruta in health health/booking health/space health/identity health/audit; do
  curl -fsS --retry 12 --retry-delay 5 --retry-all-errors "http://localhost:${PUERTO_GATEWAY}/${ruta}" > /dev/null
done

"${COMPOSE[@]}" ps
docker image ls --filter "reference=wsmbackend/*" --format "table {{.Repository}}\t{{.Tag}}\t{{.ID}}"
