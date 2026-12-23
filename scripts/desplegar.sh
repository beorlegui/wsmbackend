#!/usr/bin/env bash
set -euo pipefail

IMAGEN_VERSION="${IMAGEN_VERSION:-${VERSION:-$(git rev-parse --short HEAD)}}"
PUERTO_GATEWAY="${PUERTO_GATEWAY:-5000}"
: "${SQLSERVER_PASSWORD:?falta SQLSERVER_PASSWORD}"
: "${JWT_SECRET:?falta JWT_SECRET}"
: "${KEYCLOAK_PASSWORD:?falta KEYCLOAK_PASSWORD}"
PUERTO_KEYCLOAK="${PUERTO_KEYCLOAK:-8081}"
# MSBuild interpreta la variable de entorno VERSION como la version del
# proyecto y falla si es un hash de git. Solo se exporta para docker compose.
unset VERSION
export SQLSERVER_PASSWORD JWT_SECRET KEYCLOAK_PASSWORD PUERTO_KEYCLOAK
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

export PUERTO_GATEWAY
export VERSION="$IMAGEN_VERSION"
COMPOSE=(docker compose -p wsmbackend)

"${COMPOSE[@]}" pull sqlserver
for servicio in keycloak api-gateway identity-service audit-service booking-service space-service; do
  "${COMPOSE[@]}" build "${servicio}"
done

"${COMPOSE[@]}" up -d --remove-orphans --wait --wait-timeout 300

for ruta in health health/booking health/space health/identity health/audit; do
  curl -fsS --retry 12 --retry-delay 5 --retry-all-errors "http://localhost:${PUERTO_GATEWAY}/${ruta}" > /dev/null
done

echo "Comprobando el acceso con Keycloak"
TOKEN=$(curl -fsS --retry 12 --retry-delay 5 --retry-all-errors \
  "http://localhost:${PUERTO_KEYCLOAK}/realms/alpha-bank-realm/protocol/openid-connect/token" \
  --data-urlencode "grant_type=password" \
  --data-urlencode "client_id=workspace-manager-api" \
  --data-urlencode "username=admin@alphabank.gr" \
  --data-urlencode "password=${KEYCLOAK_PASSWORD}" \
  | python3 -c 'import json,sys; print(json.load(sys.stdin)["access_token"])')
curl -fsS --retry 6 --retry-delay 5 --retry-all-errors \
  -H "Authorization: Bearer ${TOKEN}" "http://localhost:${PUERTO_GATEWAY}/api/buildings" > /dev/null

"${COMPOSE[@]}" ps
docker image ls --filter "reference=wsmbackend/*" --format "table {{.Repository}}\t{{.Tag}}\t{{.ID}}"
