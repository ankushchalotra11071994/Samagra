# Build context is BackEnd/ — same as BackEnd/Dockerfile.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Services/Shipping/Shipping.API/Shipping.API.csproj Services/Shipping/Shipping.API/
COPY BuildingBlocks/Samagra.Contracts/Samagra.Contracts.csproj BuildingBlocks/Samagra.Contracts/
RUN dotnet restore Services/Shipping/Shipping.API/Shipping.API.csproj

COPY BuildingBlocks/ BuildingBlocks/
COPY Services/ Services/
RUN dotnet publish Services/Shipping/Shipping.API/Shipping.API.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "Shipping.API.dll"]
