# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY NuGet.config ./
COPY global.json ./
COPY Directory.Build.props ./
COPY Directory.Packages.props ./
COPY .editorconfig ./
COPY src/Comicteca.Domain/Comicteca.Domain.csproj src/Comicteca.Domain/
COPY src/Comicteca.Application/Comicteca.Application.csproj src/Comicteca.Application/
COPY src/Comicteca.Infrastructure/Comicteca.Infrastructure.csproj src/Comicteca.Infrastructure/
COPY src/Comicteca.Infrastructure.SqlServer/Comicteca.Infrastructure.SqlServer.csproj src/Comicteca.Infrastructure.SqlServer/
COPY src/Comicteca.Client/Comicteca.Client.csproj src/Comicteca.Client/
COPY src/Comicteca.Api/Comicteca.Api.csproj src/Comicteca.Api/
# GitHub Packages exige token incluso para leer paquetes públicos: entra como
# secreto de BuildKit y no queda en ninguna capa de la imagen.
RUN --mount=type=secret,id=github_token \
    GH_PACKAGES_TOKEN="$(cat /run/secrets/github_token)" \
    dotnet restore src/Comicteca.Api/Comicteca.Api.csproj

COPY src/ src/
# Conjunto de demostración inventado; la pila local monta la colección real
# desde .datos/coleccion.csv en /import y nunca usa este archivo.
COPY data/ data/
RUN dotnet publish src/Comicteca.Api/Comicteca.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Ubuntu 24.04 publica libc6/libc-bin 2.39-0ubuntu8.13, que corrige
# CVE-2026-136270; la imagen base todavía trae 2.39-0ubuntu8.12. Se suben en la
# misma capa para no publicar un CVE que ya tiene corrección.
RUN apt-get update \
    && apt-get upgrade -y libc6 libc-bin \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

RUN mkdir -p /data \
    && chown $APP_UID /data

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production

USER $APP_UID

EXPOSE 8080

ENTRYPOINT ["dotnet", "Comicteca.Api.dll"]
