# wsmbackend

Backend de WorkSpaceManager en .NET 8 con integración continua y pruebas automáticas en GitHub Actions.

## Estructura

- `WorkSpaceManager_FullStack/src/Services/`: microservicios ApiGateway, Audit, BookingService, Identity y SpaceManagementService.
- `WorkSpaceManager_FullStack/src/Shared/`: librerías compartidas Common, DTOs y Models.
- `pruebas/WorkSpaceManager.PruebasUnitarias/`: pruebas unitarias de las respuestas de la API, la paginación y el servicio de JWT.
- `pruebas/WorkSpaceManager.PruebasIntegracion/`: pruebas de integración de la API de reservas.
- `ci/`: detector de cambios que calcula qué proyectos .NET se tienen que compilar.
- `.github/workflows/`: workflows de integración continua y de pruebas.
- `WorkSpaceManager.sln`: solución con todos los proyectos.

## Integración continua

`ci.yml` se ejecuta en cada push y pull request a `main`. Primero lanza las pruebas del detector de cambios y calcula qué proyectos se han visto afectados por el diff. Después compila en paralelo solo esos proyectos, con un job por proyecto. Si el cambio afecta a `ci/`, a la configuración global de .NET o al propio `ci.yml`, compila todos los proyectos.

Los proyectos de prueba no entran en ese cálculo porque tienen workflows propios:

- `pruebas-unitarias.yml`: ejecuta las pruebas unitarias y publica el fichero `.trx` como artefacto.
- `pruebas-integracion.yml`: ejecuta las pruebas de integración y publica el fichero `.trx` como artefacto.

Los tres workflows se ejecutan en el runner self-hosted del repositorio con la etiqueta `gpi-container`.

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
