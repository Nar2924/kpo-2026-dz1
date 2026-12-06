FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/VyshBuild.Contracts/VyshBuild.Contracts.csproj src/VyshBuild.Contracts/
COPY src/VyshBuild.Store/VyshBuild.Store.csproj src/VyshBuild.Store/
RUN dotnet restore src/VyshBuild.Store/VyshBuild.Store.csproj
COPY src/VyshBuild.Contracts/ src/VyshBuild.Contracts/
COPY src/VyshBuild.Store/ src/VyshBuild.Store/
RUN dotnet publish src/VyshBuild.Store/VyshBuild.Store.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish/ ./
RUN mkdir -p /data/artifacts && chown "$APP_UID" /data/artifacts
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshBuild.Store.dll"]
