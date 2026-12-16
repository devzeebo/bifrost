FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Bifrost.Secrets.Contracts net/Domains/Bifrost.Secrets.Contracts
COPY net/Domains/Bifrost.Projects.Contracts net/Domains/Bifrost.Projects.Contracts
COPY net/Infrastructure/Bifrost.Configuration net/Infrastructure/Bifrost.Configuration
COPY net/Infrastructure/Bifrost.Rpc.Abstractions net/Infrastructure/Bifrost.Rpc.Abstractions
COPY net/Infrastructure/Bifrost.Rpc.Generators net/Infrastructure/Bifrost.Rpc.Generators
COPY net/Infrastructure/Bifrost.Rpc net/Infrastructure/Bifrost.Rpc
COPY net/Infrastructure/Bifrost.MessageBus.Abstractions net/Infrastructure/Bifrost.MessageBus.Abstractions
COPY net/Domains/Bifrost.Secrets net/Domains/Bifrost.Secrets
RUN dotnet publish net/Domains/Bifrost.Secrets/Bifrost.Secrets.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Bifrost.Secrets.dll"]
