# wsmbackend

Backend de WorkSpaceManager en .NET 8 con integración continua y pruebas automáticas en GitHub Actions.

## Estructura

- `WorkSpaceManager_FullStack/src/Services/`: microservicios ApiGateway, Audit, BookingService, Identity y SpaceManagementService.
- `WorkSpaceManager_FullStack/src/Shared/`: librerías compartidas Common, DTOs y Models.
- `pruebas/WorkSpaceManager.PruebasUnitarias/`: pruebas unitarias de las respuestas de la API, la paginación y el servicio de JWT.
- `pruebas/WorkSpaceManager.PruebasIntegracion/`: pruebas de integración de la API de reservas.
- `pruebas/WorkSpaceManager.PruebasIntegracionEspacios/`: pruebas de integración de la API de edificios y plantas.
- `ci/`: detector de cambios que calcula qué proyectos .NET se tienen que compilar.
- `.github/workflows/`: workflows de integración continua y de pruebas.
- `WorkSpaceManager.sln`: solución con todos los proyectos.

## Integración continua

`ci.yml` se ejecuta en cada pull request a `main` y, al hacer push a `main`, dentro de `despliegue.yml`. Primero lanza las pruebas del detector de cambios y calcula qué proyectos se han visto afectados por el diff. Después compila en paralelo solo esos proyectos, con un job por proyecto. Si el cambio afecta a `ci/`, a la configuración global de .NET o al propio `ci.yml`, compila todos los proyectos.

Los proyectos de prueba no entran en ese cálculo porque tienen workflows propios:

- `pruebas-unitarias.yml`: ejecuta las pruebas unitarias y publica el fichero `.trx` como artefacto.
- `pruebas-integracion.yml`: ejecuta las pruebas de integración y publica el fichero `.trx` como artefacto.

Además hay workflows de secretos (`secretos.yml`), SAST (`sast.yml`), calidad (`calidad.yml`), SBOM (`sbom.yml`) y code churn (`churn.yml`).

## Despliegue

`despliegue.yml` se ejecuta en cada push a `main` que cambia código o configuración y en cada etiqueta `v*`. Solo despliega si pasan la compilación, las pruebas unitarias y de integración, la revisión de secretos y el análisis SAST. Levanta con Docker Compose SQL Server, Keycloak y los cinco servicios, y comprueba las rutas `/health` y una petición autenticada.

Necesita los secretos `SQLSERVER_PASSWORD`, `JWT_SECRET` y `KEYCLOAK_PASSWORD` en el entorno `production` o en el repositorio.

## Runner

Todos los workflows se ejecutan en el runner self-hosted del contenedor, con la etiqueta `gpi-container`.

## Métricas DORA

`monitor.yml` comprueba los servicios cada 15 minutos y abre o cierra una issue con la etiqueta `incidencia`. `dora.yml` calcula las cuatro métricas a partir de los despliegues a `production` y de esas issues.



## Pruebas

Las pruebas unitarias comprueban `ApiResponse`, `PagedResponse` y `JwtService` sin usar base de datos ni red.

Las pruebas de integración levantan BookingService en memoria con EF InMemory y una autenticación de prueba que lee las cabeceras `X-Usuario-Prueba`, `X-Organizacion-Prueba` y `X-Roles-Prueba`. No necesitan SQL Server ni Keycloak. Comprueban el estado de salud, el acceso sin autenticar, la creación y consulta de reservas, el conflicto de horario, el escritorio inexistente y la autorización por rol.

Para ejecutarlas en local:

```bash
python3 ci/test_detector_cambios.py -v
dotnet test pruebas/WorkSpaceManager.PruebasUnitarias/WorkSpaceManager.PruebasUnitarias.csproj
dotnet test pruebas/WorkSpaceManager.PruebasIntegracion/WorkSpaceManager.PruebasIntegracion.csproj
```

Para ver qué proyectos compilaría un diff concreto:

```bash
python3 ci/detector_cambios.py --base <commit_base> --head HEAD
```

## Configuración

Las cadenas de conexión, el secreto JWT y el secreto de Keycloak se configuran con las variables de entorno `ConnectionStrings__DefaultConnection`, `JWT__Secret` y `Keycloak__ClientSecret`. Los valores de los `appsettings.json` del repositorio están vacíos.
