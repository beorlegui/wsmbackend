FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS ejecucion
ARG SERVICIO
ARG ENSAMBLADO
ARG VERSION=local
ENV SERVICIO=${SERVICIO}
ENV ENSAMBLADO=${ENSAMBLADO}
ENV VERSION=${VERSION}
ENV ASPNETCORE_URLS=http://+:80
ENV ASPNETCORE_ENVIRONMENT=Production
LABEL org.opencontainers.image.version="${VERSION}"
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
COPY publicacion/ /app/
EXPOSE 80
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=12 CMD curl -fsS http://localhost/health || exit 1
USER $APP_UID
ENTRYPOINT ["sh", "-c", "cd /app/${SERVICIO} && exec dotnet ${ENSAMBLADO}"]
