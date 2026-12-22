# wsmbackend

Backend .NET 8 de WorkSpaceManager con integración continua incremental en GitHub Actions.

## Estructura

```
.
├── .github/workflows/
│   ├── ci.yml                 # pipeline principal (detectar cambios -> build de afectados)
│   ├── unit-tests.yml         # pruebas unitarias (xUnit)
│   ├── integration-tests.yml  # pruebas de integración de BookingService
│   └── runner-smoke.yml       # prueba mínima del runner self-hosted
├── ci/
│   ├── detector_cambios.py    # calcula los proyectos .NET afectados por un diff
│   └── test_detector_cambios.py
├── tests/
│   ├── WorkSpaceManager.UnitTests/         # ApiResponse/PagedResponse y JwtService
│   └── WorkSpaceManager.IntegrationTests/  # API BookingService (WebApplicationFactory + EF InMemory)
├── scripts/
│   └── check-env.sh           # informe de entorno del runner
├── WorkSpaceManager.sln
└── WorkSpaceManager_FullStack/src/
    ├── Services/              # ApiGateway, Audit, BookingService, Identity, SpaceManagementService
    └── Shared/                # Common, DTOs, Models
```

## Tests

- `tests/WorkSpaceManager.UnitTests` (xUnit): `ApiResponse`/`PagedResponse` y `JwtService`
  (firma y claims del JWT, expiración, refresh token). No usan base de datos ni red.
- `tests/WorkSpaceManager.IntegrationTests` (xUnit + `WebApplicationFactory` + EF InMemory):
  arrancan `BookingService` en memoria, sin SQL Server ni Keycloak. El `DbContext` de SQL Server
  se sustituye por EF InMemory y `JwtBearer` por un esquema de autenticación de prueba que lee
  las cabeceras `X-Test-User`, `X-Test-Tenant` y `X-Test-Roles`. Cubren `/health`, 401 sin
  autenticar, crear y listar reservas, conflicto de horario, recurso inexistente y autorización
  por rol.

Los proyectos que referencian `Microsoft.NET.Test.Sdk` se excluyen del grafo de
`ci/detector_cambios.py`: sus cambios no disparan el build de la aplicación. Se ejecutan en
workflows independientes (`unit-tests.yml` e `integration-tests.yml`), que corren en el runner
self-hosted con la misma configuración de `setup-dotnet` que `ci.yml` y publican el `.trx`
como artefacto.

## CI

Disparadores de `ci.yml`: `push` a `main`, `pull_request` a `main` y `workflow_dispatch`
(con opción `force_all`).

1. Job `detect` (runs-on `[self-hosted, linux, gpi-container]`):
   - Ejecuta `python3 ci/test_detector_cambios.py -v`.
   - Ejecuta `python3 ci/detector_cambios.py --base <base> --head <head>` y escribe la
     matriz de proyectos afectados en `$GITHUB_OUTPUT`.
   - Si el cambio es global (`ci/`, `.github/workflows/ci.yml`, `Directory.Build.props`,
     `global.json`, `NuGet.config`, etc.) o no se puede calcular la base, construye todos.
2. Job `build`: matriz con los proyectos afectados y no cubiertos por otro build;
   `dotnet restore` + `dotnet build` por proyecto. Si no hay proyectos afectados, no corre.

`runner-smoke.yml` solo se dispara manualmente o al cambiar `scripts/check-env.sh` /
el propio workflow, y publica `env-report.md` como artefacto.

### Requisito del runner

El runner self-hosted debe estar registrado en el repo con la etiqueta `gpi-container`
además de las que añade GitHub por defecto (`self-hosted`, `Linux`, `X64`). Debe
instalarse **fuera** del directorio del repo (por ejemplo `~/actions-runner`).

`setup-dotnet` instala por defecto en `/usr/share/dotnet`, que no es escribible por
el usuario del runner; por eso el workflow define
`DOTNET_INSTALL_DIR=${{ runner.tool_cache }}/dotnet` en ese paso.

## Pruebas locales

```bash
python3 ci/test_detector_cambios.py -v

# pruebas unitarias y de integración
dotnet test tests/WorkSpaceManager.UnitTests/WorkSpaceManager.UnitTests.csproj
dotnet test tests/WorkSpaceManager.IntegrationTests/WorkSpaceManager.IntegrationTests.csproj

# analizar un diff concreto (necesita historial git)
python3 ci/detector_cambios.py --base <sha_base> --head HEAD

# forzar build de todo
python3 ci/detector_cambios.py --all
```

## Configuración y secretos

Los `appsettings.json` del repo contienen placeholders (`CAMBIAR: ...`). No subas
credenciales reales. En el laboratorio se pueden aportar con variables de entorno
(`ConnectionStrings__DefaultConnection`, `JWT__Secret`, `Keycloak__ClientSecret`) o
con un `appsettings.Development.json` local, que está ignorado por git.

