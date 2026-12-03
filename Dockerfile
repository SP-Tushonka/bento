# Build Bento
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish Bento.csproj -c Release -o /app

# Runtime and Tooling
FROM mcr.microsoft.com/dotnet/sdk:11.0
RUN apt-get update && apt-get install -y --no-install-recommends git git-lfs p7zip-full jq curl ca-certificates sshpass openssh-client rclone xz-utils && apt-get clean && rm -rf /var/lib/apt/lists/*

# The pre-4.1 launcher's SPT.Build project shells out to pwsh in a PostBuild target. Pinned since 7.7.0 is published
# before its powershell.linux-x64 package, which fails the install.
RUN dotnet tool install --tool-path /usr/local/bin PowerShell --version 7.6.10

# 4.x server tags pin SDK 10 in global.json and 5.x tags still run net10.0 tools while building.
RUN curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --runtime dotnet --channel 9.0 --install-dir /usr/share/dotnet --skip-non-versioned-files \
    && bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet --skip-non-versioned-files \
    && rm /tmp/dotnet-install.sh

# For older 3.x builds, install their node versions
RUN set -eux; \
    for version in 20.11.1 22.12.0; do \
        curl -fsSL "https://nodejs.org/dist/v${version}/node-v${version}-linux-x64.tar.xz" -o /tmp/node.tar.xz; \
        mkdir -p "/opt/node/${version}"; \
        tar -xJf /tmp/node.tar.xz -C "/opt/node/${version}" --strip-components=1; \
        rm /tmp/node.tar.xz; \
    done
COPY --from=build /app /opt/bento

# Run. The DOTNET_RUNNING_IN_CONTAINER env variable (set by the base image) switches bento to fully-flagged mode.
ENTRYPOINT ["/opt/bento/bento"]
