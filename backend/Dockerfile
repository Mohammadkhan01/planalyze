FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY FarmOps.sln ./
COPY src/FarmOps.Domain/*.csproj src/FarmOps.Domain/
COPY src/FarmOps.Application/*.csproj src/FarmOps.Application/
COPY src/FarmOps.Infrastructure/*.csproj src/FarmOps.Infrastructure/
COPY src/FarmOps.Api/*.csproj src/FarmOps.Api/
COPY tests/FarmOps.Tests/*.csproj tests/FarmOps.Tests/
RUN dotnet restore
COPY . .
RUN dotnet publish src/FarmOps.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FarmOps.Api.dll"]
