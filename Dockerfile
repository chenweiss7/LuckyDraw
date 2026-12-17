FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY api/ api/
COPY tests/ tests/
RUN dotnet test tests/Tests.csproj -c Release
RUN dotnet publish api/LuckyDraw.Api.csproj -c Release -o /app --no-restore
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080 8081
ENTRYPOINT ["dotnet","LuckyDraw.Api.dll"]
