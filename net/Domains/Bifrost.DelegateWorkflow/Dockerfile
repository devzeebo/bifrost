FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Bifrost.DelegateWorkflow.Contracts net/Domains/Bifrost.DelegateWorkflow.Contracts
COPY net/Domains/Bifrost.Workflows.Contracts net/Domains/Bifrost.Workflows.Contracts
COPY net/Domains/Bifrost.Projects.Contracts net/Domains/Bifrost.Projects.Contracts
COPY net/Domains/Bifrost.WorkItems.Contracts net/Domains/Bifrost.WorkItems.Contracts
COPY net/Domains/Bifrost.Orchestrator.Contracts net/Domains/Bifrost.Orchestrator.Contracts
COPY net/Domains/Bifrost.Secrets.Contracts net/Domains/Bifrost.Secrets.Contracts
COPY net/Infrastructure/Bifrost.Ai net/Infrastructure/Bifrost.Ai
COPY net/Infrastructure/Bifrost.Configuration net/Infrastructure/Bifrost.Configuration
COPY net/Infrastructure/Bifrost.TypeSchema net/Infrastructure/Bifrost.TypeSchema
COPY net/Infrastructure/Bifrost.Rpc.Abstractions net/Infrastructure/Bifrost.Rpc.Abstractions
COPY net/Infrastructure/Bifrost.Rpc.Generators net/Infrastructure/Bifrost.Rpc.Generators
COPY net/Infrastructure/Bifrost.Rpc net/Infrastructure/Bifrost.Rpc
COPY net/Infrastructure/Bifrost.MessageBus.Abstractions net/Infrastructure/Bifrost.MessageBus.Abstractions
COPY net/Infrastructure/Bifrost.MessageBus.Wolverine net/Infrastructure/Bifrost.MessageBus.Wolverine
COPY net/Infrastructure/Bifrost.Workflows.Git.Abstractions net/Infrastructure/Bifrost.Workflows.Git.Abstractions
COPY net/Infrastructure/Bifrost.Workflows.Git.LibGit2 net/Infrastructure/Bifrost.Workflows.Git.LibGit2
COPY net/Domains/Bifrost.DelegateWorkflow net/Domains/Bifrost.DelegateWorkflow
RUN dotnet publish net/Domains/Bifrost.DelegateWorkflow/Bifrost.DelegateWorkflow.csproj -c Release -o /app
# Built-in git provider, loaded at startup like any other plugin from plugins/git/<name>/<name>.dll.
RUN dotnet publish net/Infrastructure/Bifrost.Workflows.Git.LibGit2/Bifrost.Workflows.Git.LibGit2.csproj -c Release -o /app/plugins/git/libgit2

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Input/output transformers run as host-side Node one-shots.
RUN apt-get update \
    && apt-get install -y --no-install-recommends nodejs \
    && rm -rf /var/lib/apt/lists/*
# Gate bodies import withSecret from here, the same path as in bifrost/node.
COPY docker/secrets.mjs /opt/bifrost/secrets.mjs
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Bifrost.DelegateWorkflow.dll"]
