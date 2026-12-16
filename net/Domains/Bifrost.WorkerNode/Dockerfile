FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Bifrost.Orchestrator.Contracts net/Domains/Bifrost.Orchestrator.Contracts
COPY net/Domains/Bifrost.WorkItems.Contracts net/Domains/Bifrost.WorkItems.Contracts
COPY net/Domains/Bifrost.Skills.Contracts net/Domains/Bifrost.Skills.Contracts
COPY net/Domains/Bifrost.Secrets.Contracts net/Domains/Bifrost.Secrets.Contracts
COPY net/Infrastructure/Bifrost.Configuration net/Infrastructure/Bifrost.Configuration
COPY net/Infrastructure/Bifrost.TypeSchema net/Infrastructure/Bifrost.TypeSchema
COPY net/Infrastructure/Bifrost.Rpc.Abstractions net/Infrastructure/Bifrost.Rpc.Abstractions
COPY net/Infrastructure/Bifrost.Rpc.Generators net/Infrastructure/Bifrost.Rpc.Generators
COPY net/Infrastructure/Bifrost.Rpc net/Infrastructure/Bifrost.Rpc
COPY net/Infrastructure/Bifrost.MessageBus.Abstractions net/Infrastructure/Bifrost.MessageBus.Abstractions
COPY net/Infrastructure/Bifrost.MessageBus.Wolverine net/Infrastructure/Bifrost.MessageBus.Wolverine
COPY net/Domains/Bifrost.WorkerNode net/Domains/Bifrost.WorkerNode
RUN dotnet publish net/Domains/Bifrost.WorkerNode/Bifrost.WorkerNode.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
# Docker engine for Sysbox DinD (script + harness workloads run in bifrost/node).
RUN apt-get update \
  && apt-get install -y --no-install-recommends ca-certificates curl iptables xz-utils \
  && curl -fsSL https://download.docker.com/linux/static/stable/x86_64/docker-27.3.1.tgz \
    | tar -xz -C /tmp \
  && mv /tmp/docker/docker /tmp/docker/dockerd /tmp/docker/docker-init /tmp/docker/docker-proxy \
       /tmp/docker/containerd /tmp/docker/containerd-shim-runc-v2 /tmp/docker/ctr /tmp/docker/runc \
       /usr/local/bin/ \
  && rm -rf /tmp/docker \
  && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
COPY docker/worker-entrypoint.sh /opt/bifrost/worker-entrypoint.sh
RUN chmod +x /opt/bifrost/worker-entrypoint.sh
ENV Bifrost__OutboxPath=/var/lib/bifrost/worker-node.db \
    Bifrost__Harness__Identity=bifrost-harness \
    Bifrost__Harness__ExecutionTimeout=01:00:00
ENTRYPOINT ["/opt/bifrost/worker-entrypoint.sh"]
