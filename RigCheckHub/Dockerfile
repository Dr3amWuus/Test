# Build from the repository root:  docker build -f RigCheckHub/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY RigCheck/Core/Remote/HubProtocol.cs RigCheck/Core/Remote/HubProtocol.cs
COPY RigCheckHub/ RigCheckHub/
RUN dotnet publish RigCheckHub/RigCheckHub.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV LISTEN_PORT=8080 DATA_DIR=/data TZ=Europe/Berlin ASPNETCORE_HTTP_PORTS=
VOLUME /data
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s CMD ["dotnet", "RigCheckHub.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "RigCheckHub.dll"]
