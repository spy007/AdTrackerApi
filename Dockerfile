FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY AdTrackerApi/AdTrackerApi.csproj AdTrackerApi/
RUN dotnet restore AdTrackerApi/AdTrackerApi.csproj
COPY AdTrackerApi/ AdTrackerApi/
WORKDIR /src/AdTrackerApi
RUN dotnet publish AdTrackerApi.csproj --configuration Release --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "AdTrackerApi.dll"]
