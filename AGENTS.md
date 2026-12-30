# Local testing

Run commands from the repository root. Use `dotnet test tests/KubernetesClient.Tests -f net10.0`
for client unit tests or `dotnet test tests/Kubectl.Tests -f net10.0` for kubectl unit tests.

For real Kubernetes tests, use `bash .devcontainer/e2e.sh` (smoke) or
`bash .devcontainer/e2e.sh net10.0 'FullyQualifiedName~PatchTest'` (focused).
Never enable `K8S_E2E_MINIKUBE` against an existing context: tests cordon nodes
and delete resources. The runner provisions and cleans up its own cluster.
See [Local Kubernetes E2E](README.md#local-kubernetes-e2e) for headless dev
container setup, AOT, and the full matrix.
