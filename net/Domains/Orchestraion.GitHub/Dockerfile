FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Orchestraion.GitHub.Contracts net/Domains/Orchestraion.GitHub.Contracts
COPY net/Domains/Orchestraion.Wake.Contracts net/Domains/Orchestraion.Wake.Contracts
COPY net/Domains/Orchestraion.Orchestrator.Contracts net/Domains/Orchestraion.Orchestrator.Contracts
COPY net/Domains/Orchestraion.Secrets.Contracts net/Domains/Orchestraion.Secrets.Contracts
COPY net/Domains/Orchestraion.Workflows.Contracts net/Domains/Orchestraion.Workflows.Contracts
COPY net/Domains/Orchestraion.DelegateWorkflow.Contracts net/Domains/Orchestraion.DelegateWorkflow.Contracts
COPY net/Infrastructure/Orchestraion.Configuration net/Infrastructure/Orchestraion.Configuration
COPY net/Infrastructure/Orchestraion.TypeSchema net/Infrastructure/Orchestraion.TypeSchema
COPY net/Infrastructure/Orchestraion.Rpc.Abstractions net/Infrastructure/Orchestraion.Rpc.Abstractions
COPY net/Infrastructure/Orchestraion.Rpc.Generators net/Infrastructure/Orchestraion.Rpc.Generators
COPY net/Infrastructure/Orchestraion.Rpc net/Infrastructure/Orchestraion.Rpc
COPY net/Infrastructure/Orchestraion.MessageBus.Abstractions net/Infrastructure/Orchestraion.MessageBus.Abstractions
COPY net/Infrastructure/Orchestraion.MessageBus.Wolverine net/Infrastructure/Orchestraion.MessageBus.Wolverine
COPY net/Domains/Orchestraion.GitHub net/Domains/Orchestraion.GitHub
RUN dotnet publish net/Domains/Orchestraion.GitHub/Orchestraion.GitHub.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Orchestraion.GitHub.dll"]
