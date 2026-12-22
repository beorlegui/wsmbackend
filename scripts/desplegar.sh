#!/usr/bin/env bash
set -euo pipefail

VERSION="${VERSION:-$(git rev-parse --short HEAD)}"
PUERTO_GATEWAY="${PUERTO_GATEWAY:-5000}"
: "${SQLSERVER_PASSWORD:?falta SQLSERVER_PASSWORD}"
: "${JWT_SECRET:?falta JWT_SECRET}"
export VERSION PUERTO_GATEWAY SQLSERVER_PASSWORD JWT_SECRET
export COMPOSE_PARALLEL_LIMIT=1
export DOTNET_NOLOGO=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

rm -rf publicacion
mkdir -p publicacion

publicar() {
  local nombre="$1"
  local proyecto="$2"
  echo "Publicando ${nombre}"
  dotnet publish "${proyecto}" --configuration Release --output "publicacion/${nombre}"
}

publicar api-gateway WorkSpaceManager_FullStack/src/Services/ApiGateway/ApiGateway.csproj
publicar identity-service WorkSpaceManager_FullStack/src/Services/Identity/IdentityService.csproj
publicar audit-service WorkSpaceManager_FullStack/src/Services/Audit/AuditService.csproj
publicar booking-service WorkSpaceManager_FullStack/src/Services/BookingService/BookingService.csproj
publicar space-service WorkSpaceManager_FullStack/src/Services/SpaceManagementService/SpaceManagementService.csproj

COMPOSE=(docker compose -p wsmbackend)

"${COMPOSE[@]}" pull sqlserver
for servicio in api-gateway identity-service audit-service booking-service space-service; do
  "${COMPOSE[@]}" build "${servicio}"
done

"${COMPOSE[@]}" up -d --remove-orphans --wait --wait-timeout 300

for ruta in health health/booking health/space health/identity health/audit; do
  curl -fsS --retry 12 --retry-delay 5 --retry-all-errors "http://localhost:${PUERTO_GATEWAY}/${ruta}" > /dev/null
done

"${COMPOSE[@]}" ps
docker image ls --filter "reference=wsmbackend/*" --format "table {{.Repository}}\t{{.Tag}}\t{{.ID}}"
