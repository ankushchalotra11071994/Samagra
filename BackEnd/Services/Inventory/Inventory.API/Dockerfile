# Build context: BackEnd/
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Services/Inventory/Inventory.API/Inventory.API.csproj Services/Inventory/Inventory.API/
RUN dotnet restore Services/Inventory/Inventory.API/Inventory.API.csproj

COPY Services/Inventory/Inventory.API/ Services/Inventory/Inventory.API/
RUN dotnet publish Services/Inventory/Inventory.API/Inventory.API.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Inventory.API.dll"]
