# wsmbackend

Backend de WorkSpaceManager en .NET 8 con integración continua y pruebas automáticas en GitHub Actions.

[![CI](https://github.com/beorlegui/wsmbackend/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/ci.yml)
[![Pruebas unitarias](https://github.com/beorlegui/wsmbackend/actions/workflows/pruebas-unitarias.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/pruebas-unitarias.yml)
[![Pruebas de integración](https://github.com/beorlegui/wsmbackend/actions/workflows/pruebas-integracion.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/pruebas-integracion.yml)
[![Calidad](https://github.com/beorlegui/wsmbackend/actions/workflows/calidad.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/calidad.yml)
[![SAST](https://github.com/beorlegui/wsmbackend/actions/workflows/sast.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/sast.yml)
[![Secretos](https://github.com/beorlegui/wsmbackend/actions/workflows/secretos.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/secretos.yml)
[![Entrega](https://github.com/beorlegui/wsmbackend/actions/workflows/despliegue.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/despliegue.yml)
[![SBOM](https://github.com/beorlegui/wsmbackend/actions/workflows/sbom.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/sbom.yml)
[![Monitor](https://github.com/beorlegui/wsmbackend/actions/workflows/monitor.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/monitor.yml)
[![Métricas DORA](https://github.com/beorlegui/wsmbackend/actions/workflows/dora.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/dora.yml)
[![Revisión de dependencias](https://github.com/beorlegui/wsmbackend/actions/workflows/dependencias.yml/badge.svg?branch=main)](https://github.com/beorlegui/wsmbackend/actions/workflows/dependencias.yml)

## Estructura

Este repositorio contiene el backend. La web está en [wsmweb](https://github.com/beorlegui/wsmweb) y la app móvil en [wsmmovil](https://github.com/beorlegui/wsmmovil).

- `WorkSpaceManager_FullStack/src/Services/`: microservicios ApiGateway, Audit, BookingService, Identity y SpaceManagementService.
- `WorkSpaceManager_FullStack/src/Shared/`: librerías compartidas Common, DTOs y Models.
- `pruebas/WorkSpaceManager.PruebasUnitarias/`: pruebas unitarias de las respuestas de la API, la paginación y el servicio de JWT.
- `pruebas/WorkSpaceManager.PruebasIntegracion/`: pruebas de integración de la API de reservas.
- `pruebas/WorkSpaceManager.PruebasIntegracionEspacios/`: pruebas de integración de la API de edificios, plantas, mesas y salas.
- `pruebas/WorkSpaceManager.PruebasIntegracionIdentidad/`: pruebas de integración de usuarios, roles, grupos y auditoría.
- `ci/`: detector de cambios que calcula qué proyectos .NET se tienen que compilar, métricas DORA y monitorización.
- `.github/workflows/`: workflows de integración continua, seguridad, despliegue y monitorización.
- `.github/dependabot.yml`: actualizaciones semanales agrupadas de NuGet, GitHub Actions y Docker.
- `docs/entrega.md`: evidencias y guion de demostración de la entrega.
- `WorkSpaceManager.sln`: solución con todos los proyectos.

## Arquitectura

```mermaid
flowchart LR
    Cliente([Cliente HTTP]) -->|localhost:5000| GW[api-gateway<br/>Ocelot :80]
    GW --> ID[identity-service :80]
    GW --> AU[audit-service :80]
    GW --> BO[booking-service :80]
    GW --> SP[space-service :80]
    ID --> SQL[(SQL Server :1433)]
    AU --> SQL
    BO --> SQL
    SP --> SQL
    GW -. valida JWT .-> KC[Keycloak :8080]
    ID -. emite JWT .-> KC
    BO -. valida JWT .-> KC
    SP -. valida JWT .-> KC
    KC -.->|127.0.0.1:8081| Admin([Consola de Keycloak])
```

Todos los servicios se ejecutan como usuario no root en contenedores separados y exponen `GET /health`, que Docker Compose usa para esperar a que el sistema completo esté sano antes de dar el despliegue por bueno.

## Flujo de CI/CD

```mermaid
flowchart TD
    PR[Pull request] --> CI[CI selectiva<br/>detector de cambios]
    PR --> TU[Pruebas unitarias]
    PR --> TI[Pruebas de integración]
    PR --> SAST[CodeQL]
    PR --> SEC[Revisión de secretos]
    PR --> CAL[Calidad<br/>SonarCloud + clean code]
    PR --> DEP[Revisión de dependencias]
    PR --> CH[Code churn]
    CI --> MERGE[Merge a main]
    TU --> MERGE
    TI --> MERGE
    SAST --> MERGE
    SEC --> MERGE
    CAL --> MERGE
    DEP --> MERGE
    MERGE --> ENT[Entrega]
    PR --> SBOM[SBOM CycloneDX]
    MERGE --> SBOM
    ENT --> PROD[Despliegue production<br/>Docker Compose + smoke test]
    PROD --> DORA[Métricas DORA]
    PROD --> MON[Monitor cada 15 min]
    MON --> INC[Issue de incidencia]
    INC --> DORA
```

## Integración continua

`ci.yml` se ejecuta en cada pull request a `main` y, al hacer push a `main`, dentro de `despliegue.yml`. Primero lanza las pruebas del detector de cambios y calcula qué proyectos se han visto afectados por el diff. Después compila en paralelo solo esos proyectos, con un job por proyecto. Si el cambio afecta a `ci/`, a la configuración global de .NET o al propio `ci.yml`, compila todos los proyectos.

Los proyectos de prueba no entran en ese cálculo porque tienen workflows propios:

- `pruebas-unitarias.yml`: ejecuta las pruebas unitarias y publica el fichero `.trx` como artefacto.
- `pruebas-integracion.yml`: ejecuta las pruebas de integración y publica el fichero `.trx` como artefacto.

Además hay workflows de secretos (`secretos.yml`), SAST (`sast.yml`), calidad (`calidad.yml`), SBOM (`sbom.yml`), revisión de dependencias (`dependencias.yml`) y code churn (`churn.yml`).

## Seguridad y cadena de suministro

- `secretos.yml` revisa todo el historial con Gitleaks.
- `sast.yml` ejecuta CodeQL para C# y Python. Se omite en PRs de Dependabot porque su token es de solo lectura y no puede publicar resultados SARIF; al mergear en `main` vuelve a ejecutarse con permisos completos.
- `dependencias.yml` usa Dependency Review y bloquea pull requests que introduzcan vulnerabilidades de severidad alta o crítica.
- `.github/dependabot.yml` agrupa actualizaciones semanales de NuGet, GitHub Actions y Docker; los PR resultantes pasan por toda la batería de CI antes de poder mergearse. Las versiones mayores se ignoran para evitar saltos automáticos incompatibles.
- `sbom.yml` genera un SBOM CycloneDX de la solución y lo publica como artefacto.
- `calidad.yml` ejecuta `dotnet format` y SonarCloud con Quality Gate y cobertura OpenCover. SonarCloud se omite en PRs de Dependabot porque GitHub no expone los secretos a esos workflows; el resto de comprobaciones de calidad y CI sí se ejecutan.

## Despliegue

`despliegue.yml` se ejecuta en cada push a `main` que cambia código o configuración y en cada etiqueta `v*`. Solo despliega si pasan la compilación, las pruebas unitarias y de integración, la revisión de secretos y el análisis SAST. Levanta con Docker Compose SQL Server, Keycloak y los cinco servicios, y comprueba las rutas `/health` y una petición autenticada.

Si el despliegue termina bien, las imágenes de los cinco servicios se suben a GitHub Packages (`ghcr.io/beorlegui/wsmbackend`) con la misma versión.

Necesita los secretos `SQLSERVER_PASSWORD`, `JWT_SECRET` y `KEYCLOAK_PASSWORD` en el entorno `production` o en el repositorio.

## Runner

Los workflows se ejecutan en el runner self-hosted del contenedor, con la etiqueta `gpi-container`. La excepción es CodeQL, que va en máquinas de GitHub porque el análisis de C# saturaba el contenedor.

## Métricas DORA

`monitor.yml` comprueba los servicios cada 15 minutos y abre o cierra una issue con la etiqueta `incidencia`. También abre y cierra un ticket en Jira si están configuradas las variables `JIRA_URL` y `JIRA_PROYECTO` y los secretos `JIRA_EMAIL` y `JIRA_TOKEN`. `dora.yml` calcula las cuatro métricas a partir de los despliegues a `production` y de esas issues.

## Documentación de la entrega

En [`docs/entrega.md`](docs/entrega.md) están las evidencias de la práctica: PRs realizados, run de despliegue correcto, mediciones de memoria, métricas DORA, guion de demostración y checklist de requisitos.

## Pruebas

Las pruebas unitarias comprueban `ApiResponse`, `PagedResponse` y `JwtService` sin usar base de datos ni red.

Las pruebas de integración levantan BookingService en memoria con EF InMemory y una autenticación de prueba que lee las cabeceras `X-Usuario-Prueba`, `X-Organizacion-Prueba` y `X-Roles-Prueba`. No necesitan SQL Server ni Keycloak. Comprueban el estado de salud, el acceso sin autenticar, la creación y consulta de reservas, el conflicto de horario, el escritorio inexistente y la autorización por rol.

Para ejecutarlas en local:

```bash
python3 ci/test_detector_cambios.py -v
dotnet test pruebas/WorkSpaceManager.PruebasUnitarias/WorkSpaceManager.PruebasUnitarias.csproj
dotnet test pruebas/WorkSpaceManager.PruebasIntegracion/WorkSpaceManager.PruebasIntegracion.csproj
dotnet test pruebas/WorkSpaceManager.PruebasIntegracionEspacios/WorkSpaceManager.PruebasIntegracionEspacios.csproj
dotnet test pruebas/WorkSpaceManager.PruebasIntegracionIdentidad/WorkSpaceManager.PruebasIntegracionIdentidad.csproj
```

Para ver qué proyectos compilaría un diff concreto:

```bash
python3 ci/detector_cambios.py --base <commit_base> --head HEAD
```

## Configuración

Las cadenas de conexión, el secreto JWT y el secreto de Keycloak se configuran con las variables de entorno `ConnectionStrings__DefaultConnection`, `JWT__Secret` y `Keycloak__ClientSecret`. Los valores de los `appsettings.json` del repositorio están vacíos.
