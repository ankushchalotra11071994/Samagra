 # Build context: BackEnd/
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Services/Payment/Payment.API/Payment.API.csproj Services/Payment/Payment.API/
RUN dotnet restore Services/Payment/Payment.API/Payment.API.csproj

COPY Services/Payment/Payment.API/ Services/Payment/Payment.API/
RUN dotnet publish Services/Payment/Payment.API/Payment.API.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Payment.API.dll"]








