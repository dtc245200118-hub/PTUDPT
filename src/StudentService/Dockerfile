FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY protos/ ./protos/
COPY src/StudyPortal.Shared/StudyPortal.Shared.csproj ./src/StudyPortal.Shared/
COPY src/StudentService/StudentService.csproj ./src/StudentService/
RUN dotnet restore src/StudentService/StudentService.csproj

COPY src/StudyPortal.Shared/ ./src/StudyPortal.Shared/
COPY src/StudentService/ ./src/StudentService/
RUN dotnet publish src/StudentService/StudentService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_HTTP_PORTS=
COPY --from=build /app/publish .

EXPOSE 5001 5101
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=5 \
  CMD curl -fsS http://localhost:5101/health || exit 1

ENTRYPOINT ["dotnet", "StudentService.dll"]
