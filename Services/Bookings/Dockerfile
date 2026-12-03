FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY EventManager.Contracts/ EventManager.Contracts/
COPY Services/Bookings/ Services/Bookings/
RUN dotnet publish Services/Bookings/EventManager.Bookings.Api/EventManager.Bookings.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "EventManager.Bookings.Api.dll"]
