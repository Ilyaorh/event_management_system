FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY EventManagement.sln ./
COPY src/EventManagement.Core/EventManagement.Core.csproj src/EventManagement.Core/
COPY src/EventManagement.Api/EventManagement.Api.csproj src/EventManagement.Api/
RUN dotnet restore src/EventManagement.Api/EventManagement.Api.csproj
COPY src/EventManagement.Core src/EventManagement.Core
COPY src/EventManagement.Api src/EventManagement.Api
RUN dotnet publish src/EventManagement.Api/EventManagement.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "EventManagement.Api.dll"]
