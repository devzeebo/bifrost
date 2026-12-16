# bifrost/node
# Script + harness runtime: cleanroom base, codegraph, and baked agent packages.
FROM node:22-bookworm AS agent
WORKDIR /src
COPY lib ./lib
WORKDIR /src/agent
COPY agent/package.json agent/package-lock.json agent/tsconfig.json agent/vite.config.ts ./
COPY agent/packages ./packages
COPY agent/apps ./apps
COPY agent/scripts ./scripts
RUN npm install -g npm@12.2.1 \
  && npm ci \
  && npm run build -w @bifrost-ai/tools \
  && npm run build -w @bifrost-ai/engines \
  && npm run build -w @bifrost-ai/engine-fireworks \
  && npm run build -w @bifrost-ai/harness \
  && npm run build -w @bifrost-ai/tool-random-number \
  && npm run build -w @bifrost-ai/tool-codegraph \
  && npm run build -w @bifrost-ai/tool-write \
  && npm run build -w @bifrost-ai/cli

FROM clanker-cleanroom/base

USER aur
RUN yay -Syu --noconfirm --needed nodejs npm \
  && yay -Scc --noconfirm

USER root
RUN pacman -Syu --noconfirm --needed openssh curl \
  && pacman -Scc --noconfirm \
  && mkdir -p /opt/bifrost /workspace \
  && curl -fsSL https://raw.githubusercontent.com/colbymchenry/codegraph/main/install.sh | sh \
  && ln -sf /root/.local/bin/codegraph /usr/local/bin/codegraph
COPY --from=agent /src/agent /opt/bifrost/agent
# tools package exports TypeScript sources that import ../../../../lib/type-schema
COPY --from=agent /src/lib /opt/bifrost/lib
COPY docker/run-script.mjs /opt/bifrost/run-script.mjs
COPY docker/run-harness.mjs /opt/bifrost/run-harness.mjs
COPY docker/secrets.mjs /opt/bifrost/secrets.mjs
ENV BIFROST_AGENT_ROOT=/opt/bifrost/agent \
    PATH="/usr/local/bin:/root/.local/bin:${PATH}"

WORKDIR /workspace
ENTRYPOINT ["node", "/opt/bifrost/run-script.mjs"]
