#!/usr/bin/env bash
set -euo pipefail

# Clear stale pid files from a previous container sharing worker_docker_data.
rm -f /var/run/docker.pid /var/run/docker.sock /run/docker.pid
rm -f /var/run/docker/containerd/containerd.pid /run/containerd/containerd.pid
mkdir -p /var/run/docker /run/containerd

# Inner dockerd for Sysbox DinD (no host docker.sock).
dockerd \
  --host=unix:///var/run/docker.sock \
  --storage-driver=overlay2 \
  >/var/log/dockerd.log 2>&1 &

for _ in $(seq 1 60); do
  if docker info >/dev/null 2>&1; then
    exec dotnet Orchestraion.WorkerNode.dll "$@"
  fi
  sleep 0.5
done

echo "worker-entrypoint: dockerd failed to become ready" >&2
tail -n 80 /var/log/dockerd.log >&2 || true
exit 1
