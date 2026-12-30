FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Orchestraion.DelegateWorkflow.Contracts net/Domains/Orchestraion.DelegateWorkflow.Contracts
COPY net/Domains/Orchestraion.Workflows.Contracts net/Domains/Orchestraion.Workflows.Contracts
COPY net/Domains/Orchestraion.Projects.Contracts net/Domains/Orchestraion.Projects.Contracts
COPY net/Domains/Orchestraion.WorkItems.Contracts net/Domains/Orchestraion.WorkItems.Contracts
COPY net/Domains/Orchestraion.Orchestrator.Contracts net/Domains/Orchestraion.Orchestrator.Contracts
COPY net/Domains/Orchestraion.Secrets.Contracts net/Domains/Orchestraion.Secrets.Contracts
COPY net/Domains/Orchestraion.Wake.Contracts net/Domains/Orchestraion.Wake.Contracts
COPY net/Infrastructure/Orchestraion.Ai net/Infrastructure/Orchestraion.Ai
COPY net/Infrastructure/Orchestraion.Configuration net/Infrastructure/Orchestraion.Configuration
COPY net/Infrastructure/Orchestraion.TypeSchema net/Infrastructure/Orchestraion.TypeSchema
COPY net/Infrastructure/Orchestraion.Rpc.Abstractions net/Infrastructure/Orchestraion.Rpc.Abstractions
COPY net/Infrastructure/Orchestraion.Rpc.Generators net/Infrastructure/Orchestraion.Rpc.Generators
COPY net/Infrastructure/Orchestraion.Rpc net/Infrastructure/Orchestraion.Rpc
COPY net/Infrastructure/Orchestraion.MessageBus.Abstractions net/Infrastructure/Orchestraion.MessageBus.Abstractions
COPY net/Infrastructure/Orchestraion.MessageBus.Wolverine net/Infrastructure/Orchestraion.MessageBus.Wolverine
COPY net/Infrastructure/Orchestraion.Workflows.Git.Abstractions net/Infrastructure/Orchestraion.Workflows.Git.Abstractions
COPY net/Infrastructure/Orchestraion.Workflows.Git.LibGit2 net/Infrastructure/Orchestraion.Workflows.Git.LibGit2
COPY net/Domains/Orchestraion.DelegateWorkflow net/Domains/Orchestraion.DelegateWorkflow
RUN dotnet publish net/Domains/Orchestraion.DelegateWorkflow/Orchestraion.DelegateWorkflow.csproj -c Release -o /app
# Built-in git provider, loaded at startup like any other plugin from plugins/git/<name>/<name>.dll.
RUN dotnet publish net/Infrastructure/Orchestraion.Workflows.Git.LibGit2/Orchestraion.Workflows.Git.LibGit2.csproj -c Release -o /app/plugins/git/libgit2

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Input/output transformers run as host-side Node one-shots.
RUN apt-get update \
    && apt-get install -y --no-install-recommends nodejs \
    && rm -rf /var/lib/apt/lists/*
# Gate bodies import withSecret from here, the same path as in orchestraion/node.
COPY docker/secrets.mjs /opt/orchestraion/secrets.mjs
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Orchestraion.DelegateWorkflow.dll"]
