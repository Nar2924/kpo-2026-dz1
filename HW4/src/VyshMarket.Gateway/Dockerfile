FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/VyshMarket.Gateway/VyshMarket.Gateway.csproj src/VyshMarket.Gateway/
RUN dotnet restore src/VyshMarket.Gateway/VyshMarket.Gateway.csproj
COPY src/VyshMarket.Gateway/ src/VyshMarket.Gateway/
RUN dotnet publish src/VyshMarket.Gateway/VyshMarket.Gateway.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshMarket.Gateway.dll"]
