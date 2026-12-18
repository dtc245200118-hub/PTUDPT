FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY protos/ ./protos/
COPY src/StudyPortal.Shared/StudyPortal.Shared.csproj ./src/StudyPortal.Shared/
COPY src/CourseService/CourseService.csproj ./src/CourseService/
RUN dotnet restore src/CourseService/CourseService.csproj

COPY src/StudyPortal.Shared/ ./src/StudyPortal.Shared/
COPY src/CourseService/ ./src/CourseService/
RUN dotnet publish src/CourseService/CourseService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_HTTP_PORTS=
COPY --from=build /app/publish .

EXPOSE 5002 5102
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=5 \
  CMD curl -fsS http://localhost:5102/health || exit 1

ENTRYPOINT ["dotnet", "CourseService.dll"]
