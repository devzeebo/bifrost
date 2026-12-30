# orchestraion/node-gh
# Derivative of orchestraion/node for script nodes that call the GitHub CLI.
FROM orchestraion/node

USER root
RUN pacman -Syu --noconfirm --needed github-cli \
  && pacman -Scc --noconfirm
