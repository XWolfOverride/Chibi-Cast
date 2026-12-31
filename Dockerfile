FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
# Framework-dependent, sin Native AOT: es un servidor en contenedor (ver AGENTS.md).
RUN dotnet publish src/ChibiCast.Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
# ffmpeg para la transcodificación a HLS.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
ENV CHIBICAST_DATA=/data \
    ASPNETCORE_URLS=http://+:8080
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "ChibiCast.Server.dll"]
