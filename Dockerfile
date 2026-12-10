# ---------- збірка ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/WebAPI/TicketWave.WebAPI.csproj -c Release -o /out/api \
 && dotnet publish src/Demo/TicketWave.Demo.csproj -c Release -o /out/demo

# ---------- Backend API (сервіс backend-api) ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /out/api .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "TicketWave.WebAPI.dll"]

# ---------- консольна демонстрація подій (сервіс event-demo) ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS demo
WORKDIR /app
COPY --from=build /out/demo .
ENTRYPOINT ["dotnet", "TicketWave.Demo.dll"]
