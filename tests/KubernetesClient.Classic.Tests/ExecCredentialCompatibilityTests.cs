using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using k8s.KubeConfigModels;
using Xunit;

namespace k8s.Tests
{
    public class ExecCredentialCompatibilityTests
    {
        [Fact]
        public void ReadsProtocolStatusNames()
        {
            var status = JsonSerializer.Deserialize<ExecCredentialResponse.ExecStatus>(
                "{\"token\":\"test\",\"expirationTimestamp\":\"2030-01-02T03:04:05Z\"}");
            var protocol = KubernetesJson.Deserialize<ExecCredentialResponse>(
                "{\"apiVersion\":\"client.authentication.k8s.io/v1\",\"status\":{\"token\":\"protocol\"}}");

            Assert.Equal("test", status.Token);
            Assert.Equal(new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc), status.ExpirationTimestamp);
            Assert.Contains("\"token\":\"test\"", JsonSerializer.Serialize(status));
            Assert.Equal("protocol", protocol.Status.Token);
        }

        [Fact]
        public void ConsumerGeneratedContextSupportsStatusAndStrictOptions()
        {
            const string json = "{\"status\":{\"token\":\"test\",\"expirationTimestamp\":\"2030-01-02T03:04:05Z\"}}";
            var context = new ConsumerExecCredentialJsonContext(new JsonSerializerOptions
            {
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            });
            var response = JsonSerializer.Deserialize(json, context.ExecCredentialResponse);

            Assert.Equal("test", response.Status.Token);
            Assert.Equal(new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc), response.Status.ExpirationTimestamp);
            Assert.Contains("\"token\":\"test\"", JsonSerializer.Serialize(response, context.ExecCredentialResponse));
            Assert.Throws<JsonException>(() =>
                JsonSerializer.Deserialize("{\"status\":{\"unexpected\":true}}", context.ExecCredentialResponse));
        }

        [Fact]
        public void ExecClusterExtensionUsesRuntimeJsonMetadata()
        {
            var extension = new NamedExtension
            {
                Name = "client.authentication.k8s.io/exec",
                Extension = new { Audience = "example" },
            };
            var cluster = new ClusterEndpoint { Server = "https://localhost", Extensions = new[] { extension } };
            var command = new ExternalExecution
            {
                ApiVersion = "client.authentication.k8s.io/v1",
                Command = "test",
                ProvideClusterInfo = true,
            };

            var customProcess = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
            var customInfo = JsonNode.Parse(customProcess.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"]);
            var customConfig = customInfo?["spec"]?["cluster"]?["config"];
            Assert.Equal(
                "example",
                (customConfig?["audience"] ?? customConfig?["Audience"])?.GetValue<string>());

            extension.Extension = new Dictionary<string, object> { ["port"] = (short)443 };
            var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
            Assert.Contains("\"port\":443", process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"]);
        }

        [Fact]
        public void ExecClusterExtensionSupportsNestedJsonNodes()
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
                        Extension = new Dictionary<string, object>
                        {
                            ["object"] = parent["object"],
                            ["nested"] = new List<object> { parent["array"], parent["value"], JsonValue.Create(7) },
                        },
                    },
                },
            };
            var command = new ExternalExecution { ApiVersion = "client.authentication.k8s.io/v1", Command = "test", ProvideClusterInfo = true };

            var process = KubernetesClientConfiguration.CreateRunnableExternalProcess(command, null, cluster);
            var config = JsonNode.Parse(process.StartInfo.EnvironmentVariables["KUBERNETES_EXEC_INFO"])["spec"]["cluster"]["config"];
            Assert.Equal(443, config["object"]["port"].GetValue<int>());
            Assert.Equal(2, config["nested"][0][1].GetValue<int>());
            Assert.Equal("example", config["nested"][1].GetValue<string>());
            Assert.Equal(7, config["nested"][2].GetValue<int>());
            Assert.Equal(443, parent["object"]["port"].GetValue<int>());
        }

        [Fact]
        public void LoadsDerCertificateAuthority()
        {
            var pem = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "assets", "ca.crt"));
            var encoded = pem.Replace("-----BEGIN CERTIFICATE-----", string.Empty)
                .Replace("-----END CERTIFICATE-----", string.Empty);
            var der = Convert.FromBase64String(encoded);
            using var certificate = new X509Certificate2(der);
            var kubeconfig = new K8SConfiguration
            {
                CurrentContext = "test",
                Clusters = new[]
                {
                    new Cluster
                    {
                        Name = "test",
                        ClusterEndpoint = new ClusterEndpoint
                        {
                            Server = "https://localhost",
                            CertificateAuthorityData = Convert.ToBase64String(der),
                        },
                    },
                },
                Contexts = new[] { new Context { Name = "test", ContextDetails = new ContextDetails { Cluster = "test" } } },
            };

            var result = KubernetesClientConfiguration.BuildConfigFromConfigObject(kubeconfig);
            Assert.Single(result.SslCaCerts);
            Assert.Equal(certificate.RawData, result.SslCaCerts[0].RawData);
        }
    }
}
