# Kubernetes C# Client

[![Github Actions Build](https://github.com/kubernetes-client/csharp/actions/workflows/buildtest.yaml/badge.svg)](https://github.com/kubernetes-client/csharp/actions/workflows/buildtest.yaml)
[![Client Capabilities](https://img.shields.io/badge/Kubernetes%20client-Silver-blue.svg?style=flat&colorB=C0C0C0&colorA=306CE8)](http://bit.ly/kubernetes-client-capabilities-badge)
[![Client Support Level](https://img.shields.io/badge/kubernetes%20client-beta-green.svg?style=flat&colorA=306CE8)](http://bit.ly/kubernetes-client-support-badge)

# Usage

[![KubernetesClient](https://img.shields.io/nuget/v/KubernetesClient)](https://www.nuget.org/packages/KubernetesClient/)

```sh
dotnet add package KubernetesClient
```

## Generate with Visual Studio

```
dotnet msbuild /Restore /t:SlnGen kubernetes-client.proj
```

## Authentication/Configuration
You should be able to use a standard KubeConfig file with this library,
see the `BuildConfigFromConfigFile` function below. Most authentication
methods are currently supported, but a few are not, see the
[known-issues](https://github.com/kubernetes-client/csharp#known-issues).

You should also be able to authenticate with the in-cluster service
account using the `InClusterConfig` function shown below.

## Monitoring
Metrics are built in to HttpClient using System.Diagnostics.DiagnosticsSource.
https://learn.microsoft.com/en-us/dotnet/core/diagnostics/built-in-metrics-system-net

There are many ways these metrics can be consumed/exposed but that decision is up to the application, not KubernetesClient itself.
https://learn.microsoft.com/en-us/dotnet/core/diagnostics/metrics-collection

## Sample Code

### Creating the client
```c#
// Load from the default kubeconfig on the machine.
var config = KubernetesClientConfiguration.BuildConfigFromConfigFile();

// Load from a specific file:
var config = KubernetesClientConfiguration.BuildConfigFromConfigFile(Environment.GetEnvironmentVariable("KUBECONFIG"));

// Load from in-cluster configuration:
var config = KubernetesClientConfiguration.InClusterConfig()

// Use the config object to create a client.
var client = new Kubernetes(config);
```

### Exec credential plugin security

Kubeconfig `exec` plugins start local processes, including while loading configuration.
Only load trusted kubeconfigs with the default `AllowAll` policy. For untrusted input,
applications can deny exec plugins or explicitly allow approved executables:

This policy is a defense-in-depth measure, not a hard security boundary. Loading a
kubeconfig from an untrusted source is inherently dangerous; handle that risk as part
of your application's overall security model, and do not rely on this policy alone.

```c#
var config = KubernetesClientConfiguration.BuildConfigFromConfigFile(
    kubeConfigPath, execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll);

var config = KubernetesClientConfiguration.BuildConfigFromConfigFile(
    kubeConfigPath,
    execCredentialPluginPolicy: ExecCredentialPluginPolicy.Allowlist(
        "kubelogin", @"C:\Program Files\Contoso\trusted-plugin.exe"));
```

The same policy parameter is available on default, stream, async, and pre-loaded-object
builders. Policies are supplied by the application, not read from kubeconfig, and
apply to both initial execution and token refresh. Denials throw
`k8s.Exceptions.ExecCredentialPluginDeniedException` before the process starts.
An empty or null allowlist is invalid, as are invalid entries.

An entry matches when its command text exactly matches the kubeconfig command or
when both resolve to the same executable using the application's `PATH`. Thus a
basename does not allow a same-named executable in an arbitrary directory. Path
resolution does not follow symlinks or support shell globs. Prefer absolute paths to
executables in application-controlled directories. The policy does not validate
arguments or executable contents. Allowlist mode rejects kubeconfig-supplied
environment variables that can alter executable resolution or inject code, including
`PATH`, dynamic-loader settings, and common language-runtime injection settings.
Ordinary variables such as `AWS_PROFILE` remain allowed. Allowing an interpreter or
other general-purpose launcher can permit arbitrary code execution. It is not a sandbox.

### Listing Objects
```c#
var namespaces = client.CoreV1.ListNamespace();
foreach (var ns in namespaces.Items) {
    Console.WriteLine(ns.Metadata.Name);
    var list = client.CoreV1.ListNamespacedPod(ns.Metadata.Name);
    foreach (var item in list.Items)
    {
        Console.WriteLine(item.Metadata.Name);
    }
}
```

### Creating and Deleting Objects
```c#
var ns = new V1Namespace
{
    Metadata = new V1ObjectMeta
    {
        Name = "test"
    }
};

var result = client.CoreV1.CreateNamespace(ns);
Console.WriteLine(result);

var status = client.CoreV1.DeleteNamespace(ns.Metadata.Name, new V1DeleteOptions());
```

## Examples

There is extensive example code in the [examples directory](https://github.com/kubernetes-client/csharp/tree/master/examples).

### Running the examples

```bash
git clone git@github.com:kubernetes-client/csharp.git
cd csharp\examples\simple
dotnet run
```

## Known issues

While the preferred way of connecting to a remote cluster from local machine is:

```c#
var config = KubernetesClientConfiguration.BuildConfigFromConfigFile();
var client = new Kubernetes(config);
```

Not all auth providers are supported at the moment [#91](https://github.com/kubernetes-client/csharp/issues/91#issuecomment-362920478). You can still connect to a cluster by starting the proxy command:

```bash
$ kubectl proxy
Starting to serve on 127.0.0.1:8001
```

and changing config:

```c#
var config = new KubernetesClientConfiguration {  Host = "http://127.0.0.1:8001" };
```

Notice that this is a workaround and is not recommended for production use.

## Testing

The project uses [XUnit](https://github.com/xunit/xunit) as unit testing framework.
The main client test suite uses xUnit v3; the other test projects use xUnit v2.
VSTest integration is retained for the existing `dotnet test` and CI coverage commands.

Run `dotnet test kubernetes-client.proj` from the repository root. Real-cluster
tests are skipped by default. For a quick client unit test run:

```bash
dotnet test tests/KubernetesClient.Tests -f net10.0
```

### Local Kubernetes E2E

Open the repository in a [Dev Container](https://containers.dev/) on a Docker
host that permits privileged containers. It restores the projects, keeps build
outputs separate from the host's `bin` and `obj` directories, and runs its own
Docker daemon without mounting the host Docker socket or kubeconfig.
For a headless run with the [Dev Container CLI](https://github.com/devcontainers/cli):

```bash
devcontainer up --workspace-folder .
devcontainer exec --workspace-folder . bash .devcontainer/e2e.sh
```

Inside the container, or on Linux/WSL with Bash, Docker, kind, kubectl, the
.NET 10.0.4xx SDK (Roslyn 5.9) and the .NET 9 runtime, run:

```bash
bash .devcontainer/e2e.sh                         # .NET 10 pod and node smoke tests
bash .devcontainer/e2e.sh net9.0 'FullyQualifiedName~PatchTest'
bash .devcontainer/e2e.sh aot 'FullyQualifiedName~VersionTestAsync'
bash .devcontainer/e2e.sh full                    # .NET 9, .NET 10 and AOT, sequentially
```

Each run creates a fresh single-node kind cluster with a temporary kubeconfig,
prints pods and events on failure, and deletes the cluster on exit. Skipped
tests and filters that match nothing fail the run. The full suite needs access
to pull workload images; the .NET Framework 4.8 Classic suite is Windows-only.
Do not set `K8S_E2E_MINIKUBE` globally: the tests modify the default namespace
and cordon nodes. If kubelet reports `inotify_init: too many open files`, stop
other local test clusters before retrying. Docker containers share the host's
inotify limits.

# Update the API model

## Prerequisites

You'll need a Linux machine with Docker.

Check out the generator project into some other directory
(henceforth `$GEN_DIR`).

```bash
cd $GEN_DIR/..
git clone https://github.com/kubernetes-client/gen
```

## Generating new swagger.json

```bash
# Where REPO_DIR points to the root of the csharp repository
cd
${GEN_DIR}/openapi/csharp.sh ${REPO_DIR}/src/KubernetesClient ${REPO_DIR}/csharp.settings
```

# Version Compatibility

| SDK Version | Kubernetes Version | .NET Targeting                                      |
|-------------|--------------------|-----------------------------------------------------|
| 22.0        | 1.38               | net9.0;net10.0;net48*;netstandard2.0*               |
| 21.0        | 1.37               | net9.0;net10.0;net48*;netstandard2.0*               |
| 20.0        | 1.36               | net8.0;net9.0;net10.0;net48*;netstandard2.0*        |
| 19.0        | 1.35               | net8.0;net9.0;net10.0;net48*;netstandard2.0*        |
| 18.0        | 1.34               | net8.0;net9.0;net10.0;net48*;netstandard2.0*        |
| 17.0        | 1.33               | net8.0;net9.0;net48*;netstandard2.0*                |
| 16.0        | 1.32               | net8.0;net9.0;net48*;netstandard2.0*                |
| 15.0        | 1.31               | net6.0;net8.0;net48*;netstandard2.0*                |
| 14.0        | 1.30               | net6.0;net8.0;net48*;netstandard2.0*                |
| 13.0        | 1.29               | net6.0;net7.0;net8.0;net48*;netstandard2.0*         |
| 12.0        | 1.28               | net6.0;net7.0;net48*;netstandard2.0*                |
| 11.0        | 1.27               | net6.0;net7.0;net48*;netstandard2.0*                |
| 10.0        | 1.26               | net6.0;net7.0;net48*;netstandard2.0*                |
| 9.1         | 1.25               | netstandard2.1;net6.0;net7.0;net48*;netstandard2.0* |
| 9.0         | 1.25               | netstandard2.1;net5.0;net6.0;net48*;netstandard2.0* |
| 8.0         | 1.24               | netstandard2.1;net5.0;net6.0;net48*;netstandard2.0* |
| 7.2         | 1.23               | netstandard2.1;net5.0;net6.0;net48*;netstandard2.0* |
| 7.0         | 1.23               | netstandard2.1;net5.0;net6.0                        |
| 6.0         | 1.22               | netstandard2.1;net5.0                               |
| 5.0         | 1.21               | netstandard2.1;net5                                 |
| 4.0         | 1.20               | netstandard2.0;netstandard2.1                       |
| 3.0         | 1.19               | netstandard2.0;net452                               |
| 2.0         | 1.18               | netstandard2.0;net452                               |
| 1.6         | 1.16               | netstandard1.4;netstandard2.0;net452;               |
| 1.4         | 1.13               | netstandard1.4;net451                               |
| 1.3         | 1.12               | netstandard1.4;net452                               |

 * Starting from `2.0`, [dotnet sdk versioning](https://github.com/kubernetes-client/csharp/issues/400) adopted
 * `Kubernetes Version` here means the version sdk models and apis were generated from
 * Kubernetes api server guarantees the compatibility with `n-2` (`n-3` after 1.28) version. for example:
   - 1.19 based sdk should work with 1.21 cluster, but not guaranteed to work with 1.22 cluster.<br>

    and vice versa:
   - 1.21 based sdk should work with 1.19 cluster, but not guaranteed to work with 1.18 cluster.<br>
Note: in practice, the sdk might work with much older clusters, at least for the more stable functionality. However, it is not guaranteed past the `n-2` (or `n-3` after 1.28 ) version. See [#1511](https://github.com/kubernetes-client/csharp/issues/1511) for additional details.<br>

    see also <https://kubernetes.io/releases/version-skew-policy/>
 * Fixes (including security fixes) are not back-ported automatically to older sdk versions. However, contributions from the community are welcomed 😊; See [Contributing](#contributing) for instructions on how to contribute.
 * `*` `KubernetesClient.Classic`: netstandard2.0 and net48 are supported with limited features


## Contributing

Please see [CONTRIBUTING.md](CONTRIBUTING.md) for instructions on how to contribute.
