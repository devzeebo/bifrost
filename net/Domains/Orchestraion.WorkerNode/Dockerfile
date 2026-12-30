FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY net/Domains/Orchestraion.Orchestrator.Contracts net/Domains/Orchestraion.Orchestrator.Contracts
COPY net/Domains/Orchestraion.WorkItems.Contracts net/Domains/Orchestraion.WorkItems.Contracts
COPY net/Domains/Orchestraion.Skills.Contracts net/Domains/Orchestraion.Skills.Contracts
COPY net/Domains/Orchestraion.Secrets.Contracts net/Domains/Orchestraion.Secrets.Contracts
COPY net/Infrastructure/Orchestraion.Configuration net/Infrastructure/Orchestraion.Configuration
COPY net/Infrastructure/Orchestraion.TypeSchema net/Infrastructure/Orchestraion.TypeSchema
COPY net/Infrastructure/Orchestraion.Rpc.Abstractions net/Infrastructure/Orchestraion.Rpc.Abstractions
COPY net/Infrastructure/Orchestraion.Rpc.Generators net/Infrastructure/Orchestraion.Rpc.Generators
COPY net/Infrastructure/Orchestraion.Rpc net/Infrastructure/Orchestraion.Rpc
COPY net/Infrastructure/Orchestraion.MessageBus.Abstractions net/Infrastructure/Orchestraion.MessageBus.Abstractions
COPY net/Infrastructure/Orchestraion.MessageBus.Wolverine net/Infrastructure/Orchestraion.MessageBus.Wolverine
COPY net/Domains/Orchestraion.WorkerNode net/Domains/Orchestraion.WorkerNode
RUN dotnet publish net/Domains/Orchestraion.WorkerNode/Orchestraion.WorkerNode.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
# Docker engine for Sysbox DinD (script + harness workloads run in orchestraion/node).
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
COPY docker/worker-entrypoint.sh /opt/orchestraion/worker-entrypoint.sh
RUN chmod +x /opt/orchestraion/worker-entrypoint.sh
ENV Orchestraion__OutboxPath=/var/lib/orchestraion/worker-node.db \
    Orchestraion__Harness__Identity=orchestraion-harness \
    Orchestraion__Harness__ExecutionTimeout=01:00:00
ENTRYPOINT ["/opt/orchestraion/worker-entrypoint.sh"]
