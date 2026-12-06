FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/VyshBuild.Contracts/VyshBuild.Contracts.csproj src/VyshBuild.Contracts/
COPY src/VyshBuild.Analyze/VyshBuild.Analyze.csproj src/VyshBuild.Analyze/
RUN dotnet restore src/VyshBuild.Analyze/VyshBuild.Analyze.csproj
COPY src/VyshBuild.Contracts/ src/VyshBuild.Contracts/
COPY src/VyshBuild.Analyze/ src/VyshBuild.Analyze/
RUN dotnet publish src/VyshBuild.Analyze/VyshBuild.Analyze.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish/ ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshBuild.Analyze.dll"]
