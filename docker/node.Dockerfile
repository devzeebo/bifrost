# orchestraion/node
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
  && npm run build -w @orchestraion/tools \
  && npm run build -w @orchestraion/engines \
  && npm run build -w @orchestraion/engine-fireworks \
  && npm run build -w @orchestraion/harness \
  && npm run build -w @orchestraion/tool-random-number \
  && npm run build -w @orchestraion/tool-codegraph \
  && npm run build -w @orchestraion/tool-pr-diff \
  && npm run build -w @orchestraion/tool-write \
  && npm run build -w @orchestraion/cli

FROM clanker-cleanroom/base

USER aur
RUN yay -Syu --noconfirm --needed nodejs npm \
  && yay -Scc --noconfirm

USER root
RUN pacman -Syu --noconfirm --needed openssh curl \
  && pacman -Scc --noconfirm \
  && mkdir -p /opt/orchestraion /workspace \
  && curl -fsSL https://raw.githubusercontent.com/colbymchenry/codegraph/main/install.sh | sh \
  && ln -sf /root/.local/bin/codegraph /usr/local/bin/codegraph
COPY --from=agent /src/agent /opt/orchestraion/agent
# tools package exports TypeScript sources that import ../../../../lib/type-schema
COPY --from=agent /src/lib /opt/orchestraion/lib
COPY docker/run-script.mjs /opt/orchestraion/run-script.mjs
COPY docker/run-harness.mjs /opt/orchestraion/run-harness.mjs
COPY docker/secrets.mjs /opt/orchestraion/secrets.mjs
ENV ORCHESTRAION_AGENT_ROOT=/opt/orchestraion/agent \
    PATH="/usr/local/bin:/root/.local/bin:${PATH}"

WORKDIR /workspace
ENTRYPOINT ["node", "/opt/orchestraion/run-script.mjs"]
