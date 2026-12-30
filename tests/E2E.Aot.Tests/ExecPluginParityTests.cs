using k8s.Exceptions;
using k8s.KubeConfigModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Xunit;

namespace k8s.Tests
{
    public class ExecPluginParityTests
    {
        private const string ApiVersion = "client.authentication.k8s.io/v1";

        [Fact]
        public void ExecCredentialUsesGeneratedJsonMetadata()
        {
            Assert.NotNull(SourceGenerationContext.Default.GetTypeInfo(typeof(ExecCredentialResponse)));
        }

        [Fact]
        public void ConsumerMetadataSupportsCustomExecClusterExtension()
        {
            var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(
                new ExternalExecution
                {
                    ApiVersion = ApiVersion,
                    Command = "test",
                    ProvideClusterInfo = true,
                },
                captureStdError: null,
                cluster: new ClusterEndpoint
                {
                    Server = "https://localhost",
                    Extensions = new[]
                    {
                        new NamedExtension
                        {
                            Name = "client.authentication.k8s.io/exec",
                            Extension = new ConsumerExecExtension { Audience = "example" },
                        },
                    },
                });

            var json = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"]);
            Assert.Equal("example", json?["spec"]?["cluster"]?["config"]?["audience"]?.GetValue<string>());
        }

        [Fact]
        public void UnregisteredExecClusterExtensionBehaviorMatchesJsonMode()
        {
            var command = new ExternalExecution
            {
                ApiVersion = ApiVersion,
                Command = "test",
                ProvideClusterInfo = true,
            };
            var cluster = new ClusterEndpoint
            {
                Server = "https://localhost",
                Extensions = new[]
                {
                    new NamedExtension
                    {
                        Name = "client.authentication.k8s.io/exec",
                        Extension = new UnregisteredExecExtension { Audience = "example" },
                    },
                },
            };

            if (JsonSerializer.IsReflectionEnabledByDefault)
            {
                var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
                var json = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"]);
                var config = json?["spec"]?["cluster"]?["config"];
                Assert.Equal("example", (config?["audience"] ?? config?["Audience"])?.GetValue<string>());
            }
            else
            {
                var exception = Assert.Throws<NotSupportedException>(() =>
                    KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster));
                Assert.Contains(nameof(UnregisteredExecExtension), exception.Message);
            }
        }

        private sealed class UnregisteredExecExtension
        {
            public string Audience { get; set; }
        }

        [Fact]
        public void ExecCredentialUsesProtocolNamesWithConsumerGeneratedMetadata()
        {
            const string json = "{\"apiVersion\":\"client.authentication.k8s.io/v1\",\"status\":" +
                "{\"expirationTimestamp\":\"2030-01-02T03:04:05Z\",\"token\":\"test-token\"," +
                "\"clientCertificateData\":\"certificate\",\"clientKeyData\":\"key\"}}";

            var context = ConsumerExecCredentialJsonContext.Default;
            var response = JsonSerializer.Deserialize(json, context.ExecCredentialResponse);

            Assert.Equal(new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc), response.Status.ExpirationTimestamp);
            Assert.Equal("test-token", response.Status.Token);
            Assert.Equal("certificate", response.Status.ClientCertificateData);
            Assert.Equal("key", response.Status.ClientKeyData);

            var status = JsonNode.Parse(JsonSerializer.Serialize(response, context.ExecCredentialResponse))["status"];
            Assert.Equal("2030-01-02T03:04:05Z", status["expirationTimestamp"].GetValue<string>());
            Assert.Equal("test-token", status["token"].GetValue<string>());
            Assert.Equal("certificate", status["clientCertificateData"].GetValue<string>());
            Assert.Equal("key", status["clientKeyData"].GetValue<string>());
            Assert.False(status.AsObject().ContainsKey("Token"));
        }

        [Fact]
        public void ExecStatusHonorsUnmappedMemberHandling()
        {
            const string json = "{\"status\":{\"token\":\"test\",\"unexpected\":true}}";
            var context = new ConsumerExecCredentialJsonContext(new JsonSerializerOptions
            {
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            });

            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize(json, context.ExecCredentialResponse));
            Assert.Equal("test", JsonSerializer.Deserialize(json, ConsumerExecCredentialJsonContext.Default.ExecCredentialResponse).Status.Token);
        }

        [Fact]
        public void KubeconfigCollectionsAcceptLists()
        {
            var config = new K8SConfiguration
            {
                Clusters = new List<Cluster> { new Cluster { Name = "first" }, new Cluster { Name = "second" } },
                Contexts = new List<Context> { new Context { Name = "first" }, new Context { Name = "second" } },
                Users = new List<User> { new User { Name = "first" }, new User { Name = "second" } },
            };

            Assert.Equal(2, config.Clusters.Count());
            Assert.Equal(2, config.Contexts.Count());
            Assert.Equal(2, config.Users.Count());
        }

        [Fact]
        public void KubeconfigCollectionsPreserveListPropertyTypes()
        {
            Assert.Equal(typeof(List<Context>), typeof(K8SConfiguration).GetProperty(nameof(K8SConfiguration.Contexts)).PropertyType);
            Assert.Equal(typeof(List<Cluster>), typeof(K8SConfiguration).GetProperty(nameof(K8SConfiguration.Clusters)).PropertyType);
            Assert.Equal(typeof(List<User>), typeof(K8SConfiguration).GetProperty(nameof(K8SConfiguration.Users)).PropertyType);
        }

        [Theory(DisableDiscoveryEnumeration = true)]
        [InlineData(false)]
        [InlineData(true)]
        public void ProgrammaticUnregisteredExtensionBehaviorMatchesJsonMode(bool nested)
        {
            object unregistered = new { Audience = "example" };
            var cluster = new ClusterEndpoint
            {
                Server = "https://localhost",
                Extensions = new[]
                {
                    new NamedExtension
                    {
                        Name = "client.authentication.k8s.io/exec",
                        Extension = nested
                            ? new Dictionary<string, object> { ["nested"] = unregistered }
                            : unregistered,
                    },
                },
            };
            var command = new ExternalExecution { ApiVersion = ApiVersion, Command = "test", ProvideClusterInfo = true };

            if (JsonSerializer.IsReflectionEnabledByDefault)
            {
                var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
                var json = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"]);
                var config = json?["spec"]?["cluster"]?["config"];
                var value = nested ? config?["nested"] : config;
                Assert.Equal("example", (value?["audience"] ?? value?["Audience"])?.GetValue<string>());
            }
            else
            {
                Assert.Throws<NotSupportedException>(() =>
                    KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster));
            }
        }

        [Fact]
        public void ProgrammaticJsonElementExtensionIsSupported()
        {
            using var document = JsonDocument.Parse("{\"audience\":\"example\",\"port\":443}");
            var cluster = new ClusterEndpoint
            {
                Server = "https://localhost",
                Extensions = new[]
                {
                    new NamedExtension
                    {
                        Name = "client.authentication.k8s.io/exec",
                        Extension = document.RootElement,
                    },
                },
            };
            var command = new ExternalExecution { ApiVersion = ApiVersion, Command = "test", ProvideClusterInfo = true };

            var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
            var config = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"])["spec"]["cluster"]["config"];
            Assert.Equal("example", config["audience"].GetValue<string>());
            Assert.Equal(443, config["port"].GetValue<int>());
        }

        [Fact]
        public void ProgrammaticJsonNodeExtensionKeepsItsParent()
        {
            var parent = JsonNode.Parse("{\"extension\":{\"port\":443}}");
            var cluster = new ClusterEndpoint
            {
                Server = "https://localhost",
                Extensions = new[]
                {
                    new NamedExtension
                    {
                        Name = "client.authentication.k8s.io/exec",
                        Extension = parent["extension"],
                    },
                },
            };
            var command = new ExternalExecution { ApiVersion = ApiVersion, Command = "test", ProvideClusterInfo = true };

            var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
            var info = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"]);
            Assert.Equal(443, info["spec"]["cluster"]["config"]["port"].GetValue<int>());
            Assert.Equal(443, parent["extension"]["port"].GetValue<int>());
        }

        [Fact]
        public void ProgrammaticNestedJsonNodesAreSupported()
        {
            var parent = JsonNode.Parse("{\"object\":{\"port\":443},\"array\":[1,2],\"value\":\"example\"}");
            var cluster = new ClusterEndpoint
            {
                Server = "https://localhost",
                Extensions = new[]
                {
                    new NamedExtension
                    {
                        Name = "client.authentication.k8s.io/exec",
                        Extension = new Dictionary<object, object>
                        {
                            ["object"] = parent["object"],
                            ["nested"] = new List<object> { parent["array"], parent["value"], JsonValue.Create(7) },
                        },
                    },
                },
            };
            var command = new ExternalExecution { ApiVersion = ApiVersion, Command = "test", ProvideClusterInfo = true };

            var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
            var config = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"])["spec"]["cluster"]["config"];
            Assert.Equal(443, config["object"]["port"].GetValue<int>());
            Assert.Equal(2, config["nested"][0][1].GetValue<int>());
            Assert.Equal("example", config["nested"][1].GetValue<string>());
            Assert.Equal(7, config["nested"][2].GetValue<int>());
            Assert.Equal(443, parent["object"]["port"].GetValue<int>());
        }

        [Theory(DisableDiscoveryEnumeration = true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void LoadsPemAndDerCertificateAuthority(bool der, bool fromFile)
        {
            var pem = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "assets", "ca.crt"));
            using var certificate = X509Certificate2.CreateFromPem(pem);
            var bytes = der ? certificate.Export(X509ContentType.Cert) : Encoding.UTF8.GetBytes(pem);
            var path = fromFile ? Path.GetTempFileName() : null;
            try
            {
                if (path != null)
                {
                    File.WriteAllBytes(path, bytes);
                }

                var cluster = new ClusterEndpoint
                {
                    Server = "https://localhost",
                    CertificateAuthority = path,
                    CertificateAuthorityData = fromFile ? null : Convert.ToBase64String(bytes),
                };
                var kubeconfig = new K8SConfiguration
                {
                    CurrentContext = "test",
                    Clusters = new List<Cluster> { new Cluster { Name = "test", ClusterEndpoint = cluster } },
                    Contexts = new List<Context> { new Context { Name = "test", ContextDetails = new ContextDetails { Cluster = "test" } } },
                };

                var result = KubernetesClientConfiguration.BuildConfigFromConfigObject(kubeconfig);
                Assert.Single(result.SslCaCerts.Cast<X509Certificate2>());
                Assert.Equal(certificate.RawData, result.SslCaCerts[0].RawData);
            }
            finally
            {
                if (path != null)
                {
                    File.Delete(path);
                }

            }
        }

        [Fact]
        public void PluginReadsLargeOutputAndAllCredentialFields()
        {
            var token = new string('a', 100000);
            var response = "{\"apiVersion\":\"" + ApiVersion + "\",\"kind\":\"ExecCredential\"," +
                "\"status\":{\"token\":\"" + token + "\",\"expirationTimestamp\":\"2030-01-02T03:04:05Z\"," +
                "\"clientCertificateData\":\"certificate\",\"clientKeyData\":\"key\"}}";
            using var plugin = new Plugin(response);

            var result = KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Config);

            Assert.Equal(token, result.Status.Token);
            Assert.Equal(new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc), result.Status.ExpirationTimestamp);
            Assert.Equal("certificate", result.Status.ClientCertificateData);
            Assert.Equal("key", result.Status.ClientKeyData);
        }

        [Theory(DisableDiscoveryEnumeration = true)]
        [InlineData("null", "api version")]
        [InlineData("{\"apiVersion\":\"wrong\"}", "api version")]
        [InlineData("{\"apiVersion\":\"client.authentication.k8s.io/v1\"}", "missing token")]
        [InlineData("{\"apiVersion\":\"client.authentication.k8s.io/v1\",\"status\":{}}", "missing token")]
        public void PluginRejectsInvalidCredentials(string response, string error)
        {
            using var plugin = new Plugin(response);
            var exception = Assert.Throws<KubeConfigException>(() =>
                KubernetesClientConfiguration.ExecuteExternalCommand(plugin.Config));
            Assert.Contains(error, exception.Message);
        }

        [Fact]
        public void KubeconfigProvidesNestedClusterExtensionToPlugin()
        {
            using var plugin = new Plugin("{\"apiVersion\":\"" + ApiVersion + "\",\"status\":{\"token\":\"test-token\"}}");
            var yaml = $@"apiVersion: v1
kind: Config
current-context: test
clusters:
- name: test
  cluster:
    server: https://localhost:6443
    extensions:
    - name: client.authentication.k8s.io/exec
      extension:
        audience: test-audience
        nested:
          enabled: true
          tags: [one, two]
          port: 443
          retries: 1
          negative: -4
          decimal: 1.25
          hex: 0xFF
contexts:
- name: test
  context:
    cluster: test
    user: test
users:
- name: test
  user:
    exec:
      apiVersion: {ApiVersion}
      command: '{EscapeYaml(plugin.Config.Command)}'
      args:
{plugin.YamlArguments()}
      provideClusterInfo: true
";
            var configPath = Path.Combine(plugin.DirectoryPath, "config");
            File.WriteAllText(configPath, yaml);

            var config = KubernetesClientConfiguration.BuildConfigFromConfigFile(configPath);

            Assert.Equal("test-token", config.AccessToken);
            var info = JsonNode.Parse(plugin.ReadExecInfo());
            Assert.Equal("https://localhost:6443", info["spec"]["cluster"]["server"].GetValue<string>());
            Assert.Equal("test-audience", info["spec"]["cluster"]["config"]["audience"].GetValue<string>());
            Assert.True(info["spec"]["cluster"]["config"]["nested"]["enabled"].GetValue<bool>());
            Assert.Equal("two", info["spec"]["cluster"]["config"]["nested"]["tags"][1].GetValue<string>());
            Assert.Equal(443, info["spec"]["cluster"]["config"]["nested"]["port"].GetValue<int>());
            Assert.Equal(1, info["spec"]["cluster"]["config"]["nested"]["retries"].GetValue<int>());
            Assert.Equal(-4, info["spec"]["cluster"]["config"]["nested"]["negative"].GetValue<int>());
            Assert.Equal(1.25, info["spec"]["cluster"]["config"]["nested"]["decimal"].GetValue<double>());
            Assert.Equal(255, info["spec"]["cluster"]["config"]["nested"]["hex"].GetValue<int>());

        }

        private static string EscapeYaml(string text) => text.Replace("'", "''");

        private sealed class Plugin : IDisposable
        {
            private readonly bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            private readonly string infoPath;

            public Plugin(string response)
            {
                DirectoryPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(DirectoryPath);
                infoPath = Path.Combine(DirectoryPath, "info");
                var script = Path.Combine(DirectoryPath, windows ? "plugin.cmd" : "plugin.sh");
                var content = new StringBuilder();
                content.AppendLine(windows ? "@echo off" : "#!/bin/sh");
                content.AppendLine(windows
                    ? $"set KUBERNETES_EXEC_INFO > \"{infoPath}\""
                    : $"printf '%s' \"$KUBERNETES_EXEC_INFO\" > '{infoPath}'");
                for (var i = 0; i < response.Length; i += 1024)
                {
                    var chunk = response.Substring(i, Math.Min(1024, response.Length - i));
                    content.AppendLine(windows ? $"echo {chunk}" : $"printf '%s\\n' '{chunk}'");
                }

                File.WriteAllText(script, content.ToString());
                Config = new ExternalExecution
                {
                    ApiVersion = ApiVersion,
                    Command = windows ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe") : "/bin/sh",
                    Arguments = windows ? new List<string> { "/c", $"\"{script}\"" } : new List<string> { $"\"{script}\"" },
                    ProvideClusterInfo = true,
                };
            }

            public string DirectoryPath { get; }
            public ExternalExecution Config { get; }

            public string YamlArguments()
            {
                var result = new StringBuilder();
                foreach (var argument in Config.Arguments)
                {
                    result.AppendLine($"      - '{EscapeYaml(argument)}'");
                }

                return result.ToString();
            }

            public string ReadExecInfo()
            {
                var text = File.ReadAllText(infoPath).Trim();
                const string prefix = "KUBERNETES_EXEC_INFO=";
                return text.StartsWith(prefix, StringComparison.Ordinal) ? text.Substring(prefix.Length) : text;
            }

            public void Dispose() => Directory.Delete(DirectoryPath, true);
        }
    }
}
