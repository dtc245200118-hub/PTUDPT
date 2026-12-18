FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY protos/ ./protos/
COPY src/StudyPortal.Shared/StudyPortal.Shared.csproj ./src/StudyPortal.Shared/
COPY src/GraphQlGateway/GraphQlGateway.csproj ./src/GraphQlGateway/
RUN dotnet restore src/GraphQlGateway/GraphQlGateway.csproj

COPY src/StudyPortal.Shared/ ./src/StudyPortal.Shared/
COPY src/GraphQlGateway/ ./src/GraphQlGateway/
RUN dotnet publish src/GraphQlGateway/GraphQlGateway.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_HTTP_PORTS=
COPY --from=build /app/publish .

EXPOSE 5080
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=5 \
  CMD curl -fsS http://localhost:5080/health || exit 1

ENTRYPOINT ["dotnet", "GraphQlGateway.dll"]
