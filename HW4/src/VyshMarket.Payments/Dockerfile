FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/VyshMarket.Contracts/VyshMarket.Contracts.csproj src/VyshMarket.Contracts/
COPY src/VyshMarket.Messaging/VyshMarket.Messaging.csproj src/VyshMarket.Messaging/
COPY src/VyshMarket.Payments/VyshMarket.Payments.csproj src/VyshMarket.Payments/
RUN dotnet restore src/VyshMarket.Payments/VyshMarket.Payments.csproj
COPY src/VyshMarket.Contracts/ src/VyshMarket.Contracts/
COPY src/VyshMarket.Messaging/ src/VyshMarket.Messaging/
COPY src/VyshMarket.Payments/ src/VyshMarket.Payments/
RUN dotnet publish src/VyshMarket.Payments/VyshMarket.Payments.csproj -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /publish ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "VyshMarket.Payments.dll"]
