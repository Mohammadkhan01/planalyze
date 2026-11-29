FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY TaskFlow.sln ./
COPY src/TaskFlow.Domain/*.csproj src/TaskFlow.Domain/
COPY src/TaskFlow.Application/*.csproj src/TaskFlow.Application/
COPY src/TaskFlow.Infrastructure/*.csproj src/TaskFlow.Infrastructure/
COPY src/TaskFlow.Api/*.csproj src/TaskFlow.Api/
COPY tests/TaskFlow.Tests/*.csproj tests/TaskFlow.Tests/
RUN dotnet restore
COPY . .
RUN dotnet publish src/TaskFlow.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "TaskFlow.Api.dll"]
