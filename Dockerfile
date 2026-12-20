FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/NotificationsWorker/NotificationsWorker.csproj src/NotificationsWorker/
RUN dotnet restore src/NotificationsWorker/NotificationsWorker.csproj
COPY src/ src/
RUN dotnet publish src/NotificationsWorker/NotificationsWorker.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
USER app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "NotificationsWorker.dll"]
