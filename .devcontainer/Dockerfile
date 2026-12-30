FROM mcr.microsoft.com/devcontainers/dotnet:3-10.0-noble

# The .NET 10 SDK builds both targets; net9.0 tests also need the ASP.NET Core runtime.
COPY --from=mcr.microsoft.com/dotnet/aspnet:9.0-noble /usr/share/dotnet/shared/ /usr/share/dotnet/shared/
COPY --from=registry.k8s.io/kubectl:v1.32.2 /bin/kubectl /usr/local/bin/kubectl

ARG KIND_VERSION=v0.27.0
RUN set -eux; \
    cd /tmp; \
    binary="kind-linux-$(dpkg --print-architecture)"; \
    url="https://kind.sigs.k8s.io/dl/${KIND_VERSION}/${binary}"; \
    curl -fsSL "$url" -o "$binary"; \
    curl -fsSL "$url.sha256sum" | sha256sum -c -; \
    install -m 0755 "$binary" /usr/local/bin/kind; \
    rm "$binary"
