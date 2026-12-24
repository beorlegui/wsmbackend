# Entrega GPI II — Evidencias de CI/CD, seguridad y operación

Repositorio: [beorlegui/wsmbackend](https://github.com/beorlegui/wsmbackend)  
Otros entregables: [wsmweb](https://github.com/beorlegui/wsmweb) y [wsmmovil](https://github.com/beorlegui/wsmmovil), cada uno con su propio pipeline  
Fecha de las evidencias: 24/12/2026

## 1. Resumen

El proyecto tiene un pipeline completo en GitHub Actions sobre un runner self-hosted en la VM del laboratorio. CodeQL se ejecuta en máquinas de GitHub porque el análisis de C# saturaba la VM:

- Integración continua selectiva por proyecto afectado.
- Pruebas unitarias y de integración con artefactos `.trx`.
- Seguridad: revisión de secretos, SAST con CodeQL, SonarCloud, SBOM y Dependency Review.
- Despliegue en `production` con Docker Compose, healthchecks y smoke test autenticado contra Keycloak.
- Publicación de las imágenes de los cinco servicios en GitHub Packages.
- Monitorización periódica con apertura/cierre automático de incidencias en GitHub y Jira.
- Cálculo automático de las cuatro métricas DORA.
- Actualizaciones de dependencias con Dependabot.

El último despliegue verificado está en verde y los siete contenedores están `healthy`.

## 2. Pull requests realizados

| PR | Rama | Cambios principales |
|---|---|---|
| #1 | `mejoras` | Keycloak ejecutado como usuario no root (`USER 1000`), `EnsureCreatedAsync()` en los cuatro servicios y exclusión de `ci/**` y `**/Program.cs` en la cobertura de SonarCloud. Quality Gate y checks en verde. |
| #2 | `fix/version-despliegue` | Corrige la colisión de la variable `VERSION` con MSBuild: se usa `IMAGEN_VERSION` para publicar y `VERSION` solo se exporta para Docker Compose. Checks en verde. |
| #3 | `fix/gateway-health` | Elimina `Urls: http://0.0.0.0:5000` de `ApiGateway/appsettings.json` para que el contenedor escuche en el puerto 80, y atiende `GET /health` antes de Ocelot para evitar el 404. Checks en verde. |
| #4 | `entrega/dependabot-y-documentacion` | Añade Dependabot, `dependencias.yml` con Dependency Review, badges y diagramas Mermaid en el README y este documento de evidencias. Checks en verde tras habilitar Dependency Graph y Dependabot alerts. |
| #10 | `chore/dependabot-sin-mayores` | Dependabot solo propone versiones menores y parches. |
| #16, #17 y #18 | `fix/sonar-dependabot`, `fix/codeql-dependabot`, `fix/dependabot-pr-user` | Omite SonarCloud y CodeQL en los PRs de Dependabot, que no tienen secretos ni permisos de escritura. |
| #19 | `fix/lead-time` | Corrige el lead time del primer despliegue, que solo contaba el commit del merge. |
| #20 | `feat/serilog-reservas` | Prueba de integración: añade la dependencia Serilog.AspNetCore a BookingService. Solo se compila ese servicio. |
| #23 | `feat/jira` | El monitor abre y cierra también un ticket en Jira. |
| #26 | `test/identidad-y-auditoria` | Pruebas de identidad, auditoría, mesas y salas, publicación de las imágenes y CodeQL en máquinas de GitHub. |

## 3. Evidencia del despliegue

- Run correcto: [Entrega 51333762878](https://github.com/beorlegui/wsmbackend/actions/runs/51333762878) sobre el commit `0481570`.
- Jobs completados en verde: secretos, pruebas de integración, SAST Python, SAST C#, detección de cambios, pruebas unitarias, compilación de `ApiGateway` y `Desplegar en production`.
- Durante el despliegue se publicaron los cinco servicios, se construyeron sus imágenes, se levantó el entorno y se ejecutó el smoke test:
  - `GET /health` en gateway.
  - `GET /health/booking`, `/health/space`, `/health/identity` y `/health/audit`.
  - Obtención de token en Keycloak.
  - `GET /api/buildings` autenticado.
- Todos los contenedores terminaron `healthy`.

Problemas reales detectados y corregidos durante la puesta en marcha:

1. Faltaba el secreto `KEYCLOAK_PASSWORD`.
2. Un `VERSION` con formato de hash de git rompía `dotnet publish` al interpretarlo MSBuild.
3. El disco de 20G de la VM se llenó durante el primer despliegue; se limpiaron contenedores/imágenes de prácticas anteriores y cachés del runner.
4. El gateway escuchaba en el puerto 5000 en lugar de 80 y Ocelot interceptaba `/health`.

Despliegue de la prueba de integración (PR #20): [Entrega 51421252389](https://github.com/beorlegui/wsmbackend/actions/runs/51421252389). Solo se compiló BookingService.

Despliegue con Jira (PR #23): [Entrega 51430411204](https://github.com/beorlegui/wsmbackend/actions/runs/51430411204).

Último despliegue (PR #26): [Entrega 51550998639](https://github.com/beorlegui/wsmbackend/actions/runs/51550998639). Es el primero que publica las imágenes, con la versión `bb4a633`. GitHub rechazó dos de ellas al crear sus paquetes y hubo que repetir dos veces ese job; el despliegue no se vio afectado.

## 4. Memoria y disco en la VM

Medición con `free -h` y `docker stats --no-stream`:

| Estado | Memoria usada | Memoria disponible | Swap usado |
|---|---:|---:|---:|
| Línea base sin contenedores | 1,3Gi | 6,7Gi | 76Mi |
| Servicios desplegados | 3,8Gi | 4,2Gi | 266Mi |

Consumo por contenedor con los servicios levantados:

| Contenedor | CPU | Memoria | % memoria |
|---|---:|---:|---:|
| sqlserver | 5,13 % | 1,875GiB | 23,44 % |
| keycloak | 3,82 % | 439,7MiB | 5,37 % |
| audit-service | 0,01 % | 135,6MiB | 1,66 % |
| space-service | 0,01 % | 103,9MiB | 1,27 % |
| identity-service | 0,01 % | 98,05MiB | 1,20 % |
| booking-service | 0,01 % | 93,02MiB | 1,14 % |
| api-gateway | 0,01 % | 58,93MiB | 0,72 % |

Los contenedores suman aproximadamente **2,85GiB**. El disco de la VM es de 20G; tras el despliegue quedaron 1,3G libres, por lo que conviene limpiar las imágenes de versiones antiguas (`docker image prune`) después de cada entrega.

## 5. Métricas DORA y monitorización

Workflow DORA: [run 51553428567](https://github.com/beorlegui/wsmbackend/actions/runs/51553428567), con el artefacto `metricas-dora`.

Valores calculados a los 30 días (24/12/2026):

| Métrica | Valor |
|---|---:|
| Despliegues | 17 (7 correctos) |
| Frecuencia de despliegue | 1,63 correctos/semana |
| Tiempo desde el primer commit hasta producción (mediana) | 1,51 h |
| Tasa de fallos de los cambios | 70,6 % |
| Tiempo de recuperación (mediana) | 0,06 h |

De los 12 despliegues que cuentan como fallidos, 10 son de la puesta en marcha (por ejemplo, secreto ausente, versión inválida, disco lleno y healthcheck del gateway) y los otros dos terminaron bien, pero cuentan por las incidencias provocadas en las pruebas. Desde el primer despliegue correcto, los siete han terminado bien.

### Demostración del ciclo de incidencia

`monitor.yml` comprueba cada 15 minutos las rutas de salud y abre o cierra una issue con etiqueta `incidencia`, y también un ticket en Jira. GitHub no garantiza esa frecuencia: el 23/12 solo lanzó dos ejecuciones programadas. Para demostrar el ciclo completo y generar un valor de MTTR:

```bash
docker stop wsmbackend-identity-service-1
```

Lanzar `Monitor` desde GitHub Actions (o con `gh workflow run monitor.yml -R beorlegui/wsmbackend --ref main`). Debe aparecer una issue `[monitor] El servicio no responde` con la etiqueta `incidencia`.

```bash
docker start wsmbackend-identity-service-1
```

Esperar a que el contenedor vuelva a estar `healthy` y lanzar `Monitor` de nuevo. La issue se cierra automáticamente con un comentario. Al lanzar `Métricas DORA` se actualiza `tiempo_recuperacion_horas`.

Resultado de la prueba: la [incidencia #21](https://github.com/beorlegui/wsmbackend/issues/21) se abrió a las 20:58:40 y se cerró a las 21:01:24, 2 minutos y 44 segundos después.

Con Jira conectado se repitió la prueba: la [incidencia #24](https://github.com/beorlegui/wsmbackend/issues/24) y el ticket KAN-4 se abrieron y se cerraron solos. La incidencia estuvo abierta de 22:25:19 a 22:29:16, 3 minutos y 57 segundos.

## 6. Comprobación manual del entorno

```bash
docker ps --filter label=com.docker.compose.project=wsmbackend \
  --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'

for r in health health/booking health/space health/identity health/audit; do
  curl -fsS "http://localhost:5000/${r}" >/dev/null && echo "OK ${r}"
done
```

Petición autenticada (definir `KEYCLOAK_PASSWORD` en la terminal, nunca en el repositorio):

```bash
TOKEN=$(curl -fsS \
  http://localhost:8081/realms/alpha-bank-realm/protocol/openid-connect/token \
  --data-urlencode grant_type=password \
  --data-urlencode client_id=workspace-manager-api \
  --data-urlencode username=admin@alphabank.gr \
  --data-urlencode "password=${KEYCLOAK_PASSWORD}" \
  | python3 -c 'import json,sys; print(json.load(sys.stdin)["access_token"])')

curl -fsS -H "Authorization: Bearer ${TOKEN}" \
  http://localhost:5000/api/buildings
```

## 7. Seguridad y cadena de suministro

- `secretos.yml`: Gitleaks sobre todo el historial.
- `sast.yml`: CodeQL para C# y Python; se omite en PRs de Dependabot (token de solo lectura, sin permiso para publicar SARIF) y vuelve a ejecutarse en `main`.
- Cobertura en SonarCloud: 57,5 % (antes 19,2 %), con 66 pruebas.
- `calidad.yml`: `dotnet format` y SonarCloud con Quality Gate y cobertura OpenCover; SonarCloud se omite en PRs de Dependabot porque GitHub no les expone secretos.
- `sbom.yml`: SBOM CycloneDX de la solución como artefacto.
- `dependencias.yml`: Dependency Review bloquea vulnerabilidades altas o críticas en PRs.
- `.github/dependabot.yml`: actualizaciones semanales agrupadas de NuGet, GitHub Actions y Docker; se ignoran las versiones mayores para no saltar automáticamente de `.NET 8`, Keycloak 22 o acciones v4 sin revisión.
- Seguridad del repositorio habilitada: Dependency Graph, Dependabot alerts y Dependabot security updates.
- Contenedores de servicios y Keycloak ejecutados como usuario no root.

## 8. Checklist de la entrega

| Requisito | Evidencia |
|---|---|
| Integración continua selectiva | `ci.yml`, `ci/detector_cambios.py` y jobs por servicio |
| Pruebas unitarias e integración | Workflows con artefactos `.trx` y ejecución en verde |
| Secretos y SAST | `secretos.yml`, `sast.yml`, CodeQL |
| Calidad y cobertura | `calidad.yml`, SonarCloud Quality Gate en verde |
| SBOM y dependencias | `sbom.yml`, `dependencias.yml`, `.github/dependabot.yml` |
| Despliegue en production | Runs `51333762878`, `51421252389`, `51430411204` y `51550998639`, Docker Compose y smoke test autenticado |
| Imágenes versionadas | Job `Publicar imagenes` de `despliegue.yml` y GitHub Packages |
| Monitorización | `monitor.yml` con issues automáticas y tickets en Jira |
| Métricas DORA | `dora.yml`, artefacto `metricas-dora` |
| Evidencia de recursos | Tablas de memoria y Docker stats de este documento |
