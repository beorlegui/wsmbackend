FROM mcr.microsoft.com/dotnet/sdk:8.0 AS compilacion
ARG PROYECTO
ARG ENSAMBLADO
WORKDIR /src
COPY WorkSpaceManager_FullStack/src/Shared/ WorkSpaceManager_FullStack/src/Shared/
COPY WorkSpaceManager_FullStack/src/Services/ WorkSpaceManager_FullStack/src/Services/
RUN dotnet restore "${PROYECTO}"
RUN dotnet publish "${PROYECTO}" --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS ejecucion
ARG ENSAMBLADO
ARG VERSION=local
ENV ENSAMBLADO=${ENSAMBLADO}
ENV VERSION=${VERSION}
ENV ASPNETCORE_URLS=http://+:80
ENV ASPNETCORE_ENVIRONMENT=Production
LABEL org.opencontainers.image.version="${VERSION}"
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
COPY --from=compilacion /app .
EXPOSE 80
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=12 CMD curl -fsS http://localhost/health || exit 1
USER $APP_UID
ENTRYPOINT ["sh", "-c", "exec dotnet /app/${ENSAMBLADO}"]
