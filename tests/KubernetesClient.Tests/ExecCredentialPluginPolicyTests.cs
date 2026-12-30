using k8s.Authentication;
using k8s.Exceptions;
using k8s.KubeConfigModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace k8s.Tests
{
    public class ExecCredentialPluginPolicyTests
    {
        [Fact]
        public void AllowlistMatchesExactCommandsAndResolvedExecutablePaths()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            var searchDirectory = Path.Combine(directory, "bin");
            var otherDirectory = Path.Combine(directory, "other");
            Directory.CreateDirectory(searchDirectory);
            Directory.CreateDirectory(otherDirectory);

            try
            {
                var extension = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : string.Empty;
                var commandName = "trusted-plugin";
                var path = Path.Combine(searchDirectory, commandName + extension);
                var otherPath = Path.Combine(otherDirectory, commandName + extension);
                File.WriteAllText(path, string.Empty);
                File.WriteAllText(otherPath, string.Empty);

                var basenamePolicy = ExecCredentialPluginPolicy.Allowlist(commandName);
                Assert.True(basenamePolicy.Allows(commandName, searchDirectory));
                Assert.True(basenamePolicy.Allows(path, searchDirectory));
                Assert.False(basenamePolicy.Allows(otherPath, searchDirectory));
                Assert.False(basenamePolicy.Allows("untrusted-plugin", searchDirectory));
                Assert.False(basenamePolicy.Allows("trusted-plugin-other", searchDirectory));

                var pathPolicy = ExecCredentialPluginPolicy.Allowlist(path);
                Assert.True(pathPolicy.Allows(path, searchDirectory));
                Assert.True(pathPolicy.Allows(commandName, searchDirectory));
                Assert.False(pathPolicy.Allows(otherPath, searchDirectory));
                Assert.True(pathPolicy.Allows(Path.Combine(searchDirectory, ".", commandName + extension), searchDirectory));
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    Assert.True(pathPolicy.Allows(path.ToUpperInvariant(), searchDirectory));
                }
                else
                {
                    Assert.False(pathPolicy.Allows(path.ToUpperInvariant(), searchDirectory));
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(".")]
        [InlineData("..")]
        [InlineData("plugins/trusted-plugin")]
        [InlineData("*")]
        [InlineData("trusted?plugin")]
        [InlineData("trusted\"plugin")]
        [InlineData("trusted\rplugin")]
        [InlineData("trusted\nplugin")]
        [InlineData("trusted\0plugin")]
        public void InvalidAllowlistEntriesAreRejected(string entry)
        {
            Assert.Throws<ArgumentException>(() => ExecCredentialPluginPolicy.Allowlist("trusted-plugin", entry));
        }

        [Fact]
        public void EmptyAndNullAllowlistsAreRejected()
        {
            Assert.Throws<ArgumentException>(() => ExecCredentialPluginPolicy.Allowlist());
            Assert.Throws<ArgumentNullException>(() => ExecCredentialPluginPolicy.Allowlist(null));
        }

        [Fact]
        public void AllowlistCopiesApplicationInput()
        {
            var entries = new[] { "trusted-plugin" };
            var policy = ExecCredentialPluginPolicy.Allowlist(entries);
            entries[0] = "untrusted-plugin";
            Assert.True(policy.Allows("trusted-plugin"));
            Assert.False(policy.Allows("untrusted-plugin"));
        }

        [Fact]
        public void EmbeddedQuotesCannotBypassBasenamePolicy()
        {
            using var plugin = new TestPlugin();
            plugin.Exec.Command += $"\" \"{Path.Combine(Path.GetTempPath(), "unused", "trusted-plugin")}";
            var policy = ExecCredentialPluginPolicy.Allowlist("trusted-plugin");
            Assert.False(policy.Allows(plugin.Exec.Command));
            Assert.Throws<ExecCredentialPluginDeniedException>(() =>
                KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Exec, policy));
            Assert.False(File.Exists(plugin.Marker));
        }

        [Fact]
        public void WindowsAbsolutePathsIncludeUncAndForwardSlashes()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return;
            }

            foreach (var path in new[] { @"\\server\share\trusted-plugin.exe", "C:/plugins/trusted-plugin.exe" })
            {
                var policy = ExecCredentialPluginPolicy.Allowlist(path);
                Assert.True(policy.Allows(path));
                Assert.False(policy.Allows("trusted-plugin.exe"));
            }

            Assert.Throws<ArgumentException>(() => ExecCredentialPluginPolicy.Allowlist(@"C:trusted-plugin.exe"));
            Assert.Throws<ArgumentException>(() => ExecCredentialPluginPolicy.Allowlist(@"\plugins\trusted-plugin.exe"));
        }

        [Fact]
        public void DeniedUncCommandDoesNotProbeTheFileSystem()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return;
            }

            var policy = ExecCredentialPluginPolicy.Allowlist(@"C:\plugins\trusted-plugin.exe");
            var fileSystemWasProbed = false;

            Assert.False(policy.Allows(@"\\attacker\share\plugin.exe", @"C:\plugins", _ =>
            {
                fileSystemWasProbed = true;
                return false;
            }));
            Assert.False(fileSystemWasProbed);
        }

        [Theory]
        [InlineData("PATH")]
        [InlineData("PATHEXT")]
        [InlineData("COMSPEC")]
        [InlineData("LD_PRELOAD")]
        [InlineData("LD_LIBRARY_PATH")]
        [InlineData("DYLD_INSERT_LIBRARIES")]
        [InlineData("PYTHONPATH")]
        [InlineData("NODE_OPTIONS")]
        [InlineData("JAVA_TOOL_OPTIONS")]
        [InlineData("DOTNET_STARTUP_HOOKS")]
        public async Task AllowlistRejectsDangerousKubeconfigEnvironmentOverrides(string name)
        {
            using var plugin = new TestPlugin();
            plugin.Exec.EnvironmentVariables = new List<Dictionary<string, string>>
            {
                new Dictionary<string, string> { { "name", name }, { "value", "untrusted-value" } },
            };
            var policy = ExecCredentialPluginPolicy.Allowlist(plugin.Exec.Command);
            Assert.Throws<ExecCredentialPluginDeniedException>(() =>
                KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Exec, policy));
            plugin.WriteConfig();
            Assert.Throws<ExecCredentialPluginDeniedException>(() =>
                KubernetesClientConfiguration.BuildConfigFromConfigObject(plugin.LoadConfig(), execCredentialPluginPolicy: policy));
            var provider = new ExecTokenProvider(plugin.Exec, policy);
            await Assert.ThrowsAsync<ExecCredentialPluginDeniedException>(() =>
                provider.GetAuthenticationHeaderAsync(CancellationToken.None));
            Assert.False(File.Exists(plugin.Marker));
        }

        [Theory]
        [InlineData("AWS_PROFILE", "test-profile")]
        [InlineData("PLUGIN_SETTING", "trusted-value")]
        public void AllowlistAllowsOrdinaryKubeconfigEnvironmentOverrides(string name, string value)
        {
            using var plugin = new TestPlugin();
            plugin.Exec.EnvironmentVariables = new List<Dictionary<string, string>>
            {
                new Dictionary<string, string> { { "name", name }, { "value", value } },
            };
            var policy = ExecCredentialPluginPolicy.Allowlist(plugin.Exec.Command);

            var response = KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Exec, policy);

            Assert.Equal("test-token", response.Status.Token);
            Assert.True(File.Exists(plugin.Marker));
        }

        [Fact]
        public void AllowAllPreservesKubeconfigEnvironmentOverrides()
        {
            using var plugin = new TestPlugin();
            plugin.Exec.EnvironmentVariables = new List<Dictionary<string, string>>
            {
                new Dictionary<string, string> { { "name", "PLUGIN_SETTING" }, { "value", "trusted-value" } },
            };
            var response = KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Exec);
            Assert.Equal("test-token", response.Status.Token);
            Assert.True(File.Exists(plugin.Marker));
        }

        [Theory]
        [InlineData("deny")]
        [InlineData("unmatched")]
        public async Task DeniedPluginNeverStarts(string mode)
        {
            using var plugin = new TestPlugin();
            var policy = mode == "deny" ? ExecCredentialPluginPolicy.DenyAll :
                ExecCredentialPluginPolicy.Allowlist("another-plugin");

            var exception = Assert.Throws<ExecCredentialPluginDeniedException>(() =>
                KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Exec, policy));
            Assert.Equal(plugin.Exec.Command, exception.Command);
            Assert.Contains("denied by the application policy", exception.Message);
            Assert.False(File.Exists(plugin.Marker));

            var provider = new ExecTokenProvider(plugin.Exec, policy);
            await Assert.ThrowsAsync<ExecCredentialPluginDeniedException>(() =>
                provider.GetAuthenticationHeaderAsync(CancellationToken.None));
            Assert.False(File.Exists(plugin.Marker));
        }

        [Theory]
        [InlineData("default")]
        [InlineData("all")]
        [InlineData("basename")]
        [InlineData("path")]
        public async Task AllowedPluginRunsAndRefreshes(string mode)
        {
            using var plugin = new TestPlugin();
            if (mode == "basename")
            {
                plugin.Exec.Command = Path.GetFileName(plugin.Exec.Command);
                plugin.WriteConfig();
            }

            var policy = mode == "default" ? null :
                mode == "all" ? ExecCredentialPluginPolicy.AllowAll :
                mode == "basename" ? ExecCredentialPluginPolicy.Allowlist(Path.GetFileName(plugin.Exec.Command)) :
                ExecCredentialPluginPolicy.Allowlist(plugin.Exec.Command);
            var kubeconfig = plugin.LoadConfig();
            var config = mode == "default" ? KubernetesClientConfiguration.BuildConfigFromConfigObject(kubeconfig) :
                KubernetesClientConfiguration.BuildConfigFromConfigObject(kubeconfig, execCredentialPluginPolicy: policy);
            Assert.Equal("test-token", config.AccessToken);
            Assert.True(File.Exists(plugin.Marker));
            File.Delete(plugin.Marker);
            var header = await config.TokenProvider.GetAuthenticationHeaderAsync(CancellationToken.None);
            Assert.Equal("test-token", header.Parameter);
            Assert.True(File.Exists(plugin.Marker));
        }

        [Fact]
        public async Task ProvideClusterInfoForwardsClusterOnRunAndRefresh()
        {
            using var plugin = new TestPlugin();
            var caPath = Path.Combine(Path.GetDirectoryName(plugin.KubeconfigPath), "ca.crt");
            File.Copy("assets/ca.crt", caPath);
            var caData = Convert.ToBase64String(File.ReadAllBytes(caPath));
            plugin.Exec.ProvideClusterInfo = true;
            plugin.Cluster.CertificateAuthority = caPath;
            plugin.Cluster.DisableCompression = true;
            plugin.Cluster.Extensions = new[] { new NamedExtension { Name = "client.authentication.k8s.io/exec", Extension = new Dictionary<string, object> { { "audience", "test-audience" } } } };
            plugin.WriteConfig();

            var config = KubernetesClientConfiguration.BuildConfigFromConfigObject(plugin.LoadConfig());
            var cluster = plugin.ReadExecInfo()["spec"]["cluster"];
            Assert.NotNull(cluster);
            Assert.Equal("https://localhost", cluster["server"].GetValue<string>());
            Assert.Equal(caData, cluster["certificate-authority-data"].GetValue<string>());
            Assert.True(cluster["disable-compression"].GetValue<bool>());
            Assert.Equal("test-audience", cluster["config"]["audience"].GetValue<string>());
            File.Delete(plugin.ExecInfoPath);
            await config.TokenProvider.GetAuthenticationHeaderAsync(CancellationToken.None);
            cluster = plugin.ReadExecInfo()["spec"]["cluster"];
            Assert.NotNull(cluster);
            Assert.Equal("https://localhost", cluster["server"].GetValue<string>());
            Assert.Equal(caData, cluster["certificate-authority-data"].GetValue<string>());
            Assert.True(cluster["disable-compression"].GetValue<bool>());
            Assert.Equal("test-audience", cluster["config"]["audience"].GetValue<string>());
        }

        [Fact]
        public async Task RefreshRetainsPolicyAndChecksTheCurrentCommand()
        {
            using var plugin = new TestPlugin();
            var kubeconfig = plugin.LoadConfig();
            var config = KubernetesClientConfiguration.BuildConfigFromConfigObject(
                kubeconfig,
                execCredentialPluginPolicy: ExecCredentialPluginPolicy.Allowlist(plugin.Exec.Command));
            File.Delete(plugin.Marker);
            foreach (var user in kubeconfig.Users)
            {
                user.UserCredentials.ExternalExecution.Command = "unapproved-plugin";
            }

            await Assert.ThrowsAsync<ExecCredentialPluginDeniedException>(() =>
                config.TokenProvider.GetAuthenticationHeaderAsync(CancellationToken.None));
            Assert.False(File.Exists(plugin.Marker));
        }

        [Theory]
        [InlineData("path")]
        [InlineData("file")]
        [InlineData("async-file")]
        [InlineData("stream")]
        [InlineData("async-stream")]
        [InlineData("object")]
        public async Task ConfigBuildersEnforcePolicy(string builder)
        {
            using var plugin = new TestPlugin();
            using var stream = File.OpenRead(plugin.KubeconfigPath);
            await Assert.ThrowsAsync<ExecCredentialPluginDeniedException>(async () =>
            {
                switch (builder)
                {
                    case "path":
                        KubernetesClientConfiguration.BuildConfigFromConfigFile(
                            plugin.KubeconfigPath,
                            execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll);
                        break;
                    case "file":
                        KubernetesClientConfiguration.BuildConfigFromConfigFile(
                            new FileInfo(plugin.KubeconfigPath),
                            execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll);
                        break;
                    case "async-file":
                        await KubernetesClientConfiguration.BuildConfigFromConfigFileAsync(
                            new FileInfo(plugin.KubeconfigPath),
                            execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll).ConfigureAwait(false);
                        break;
                    case "stream":
                        KubernetesClientConfiguration.BuildConfigFromConfigFile(
                            stream,
                            execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll);
                        break;
                    case "async-stream":
                        await KubernetesClientConfiguration.BuildConfigFromConfigFileAsync(
                            stream,
                            execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll).ConfigureAwait(false);
                        break;
                    case "object":
                        KubernetesClientConfiguration.BuildConfigFromConfigObject(
                            plugin.LoadConfig(),
                            execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll);
                        break;
                }
            });
            Assert.False(File.Exists(plugin.Marker));
        }

        [Fact]
        public void DenyAllDoesNotAffectNonExecCredentials()
        {
            var config = KubernetesClientConfiguration.BuildConfigFromConfigFile(
                new FileInfo("assets/kubeconfig.yml"), "queen-anne-context",
                execCredentialPluginPolicy: ExecCredentialPluginPolicy.DenyAll);
            Assert.Equal("black-token", config.AccessToken);
        }

        private sealed class TestPlugin : IDisposable
        {
            private readonly string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

            public TestPlugin()
            {
                Directory.CreateDirectory(directory);
                Marker = Path.Combine(directory, "started");
                ExecInfoPath = Path.Combine(directory, "exec-info");
                var windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
                var script = Path.Combine(directory, windows ? "plugin.cmd" : "plugin.sh");
                var response = "{\"apiVersion\":\"client.authentication.k8s.io/v1beta1\",\"kind\":\"ExecCredential\",\"status\":{\"token\":\"test-token\"}}";
                var scriptContent = windows ?
                    $"@echo off\r\necho started > \"{Marker}\"\r\nset KUBERNETES_EXEC_INFO > \"{ExecInfoPath}\"\r\necho {response}\r\n" :
                    $"printf started > '{Marker}'\nprintf '%s' \"$KUBERNETES_EXEC_INFO\" > '{ExecInfoPath}'\nprintf '%s\\n' '{response}'\n";
                File.WriteAllText(script, scriptContent);
                Exec = new ExternalExecution
                {
                    ApiVersion = "client.authentication.k8s.io/v1beta1",
                    Command = windows ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe") : "/bin/sh",
                    Arguments = windows ? new List<string> { "/c", $"\"{script}\"" } : new List<string> { $"\"{script}\"" },
                };
                KubeconfigPath = Path.Combine(directory, "config");
                WriteConfig();
            }

            public ExternalExecution Exec { get; }

            public string Marker { get; }

            public string KubeconfigPath { get; }

            public string ExecInfoPath { get; }

            public ClusterEndpoint Cluster { get; } = new ClusterEndpoint { Server = "https://localhost", SkipTlsVerify = true };

            public K8SConfiguration LoadConfig() => KubernetesClientConfiguration.LoadKubeConfig(KubeconfigPath);

            public JsonNode ReadExecInfo()
            {
                // cmd's `set` writes NAME=value; sh writes only the value.
                const string windowsPrefix = "KUBERNETES_EXEC_INFO=";
                var text = File.ReadAllText(ExecInfoPath).Trim();
                return JsonNode.Parse(text.StartsWith(windowsPrefix, StringComparison.Ordinal) ? text.Substring(windowsPrefix.Length) : text);
            }

            public void WriteConfig()
            {
                File.WriteAllText(KubeconfigPath, KubernetesYaml.Serialize(new K8SConfiguration
                {
                    CurrentContext = "test",
                    Contexts = new[] { new Context { Name = "test", ContextDetails = new ContextDetails { Cluster = "test", User = "test" } } },
                    Clusters = new[] { new Cluster { Name = "test", ClusterEndpoint = Cluster } },
                    Users = new[] { new User { Name = "test", UserCredentials = new UserCredentials { ExternalExecution = Exec } } },
                    Preferences = new Dictionary<string, object> { { "execCredentialPluginPolicy", "AllowAll" } },
                }));
            }

            public void Dispose() => Directory.Delete(directory, true);
        }
    }
}
