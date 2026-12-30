using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace k8s.Tests
{
    public class CompressionTests
    {
        [Theory]
        [InlineData("", false)]
        [InlineData("    disable-compression: false\n", false)]
        [InlineData("    disable-compression: true\n", true)]
        public async Task KubeconfigControlsResponseCompression(string compressionSetting, bool disabled)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var yaml = "apiVersion: v1\nkind: Config\ncurrent-context: test\n" +
                    "clusters:\n- name: test\n  cluster:\n    server: http://127.0.0.1:" + port + "\n" +
                    compressionSetting +
                    "contexts:\n- name: test\n  context:\n    cluster: test\n";
                using var configStream = new MemoryStream(Encoding.UTF8.GetBytes(yaml));
                var config = KubernetesClientConfiguration.BuildConfigFromConfigFile(configStream);
                Assert.Equal(disabled, config.DisableCompression);
                config.FirstMessageHandlerSetup = handler => handler.UseProxy = false;

                var serverTask = ServeResponseAsync(listener, !disabled);
                using var client = new Kubernetes(config);
                client.HttpClient.Timeout = TimeSpan.FromSeconds(10);
                using var response = await client.HttpClient.GetAsync(config.Host).ConfigureAwait(true);
                Assert.Equal("{\"kind\":\"PodList\"}", await response.Content.ReadAsStringAsync().ConfigureAwait(true));
                Assert.Empty(response.Content.Headers.ContentEncoding);

                var headers = await serverTask.ConfigureAwait(true);
                Assert.Equal(!disabled, headers.IndexOf("Accept-Encoding: gzip", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public void HandlerSetupCanOverrideCompression()
        {
            var config = new KubernetesClientConfiguration
            {
                Host = "http://localhost",
                DisableCompression = true,
                FirstMessageHandlerSetup = handler =>
                {
                    Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
                    handler.AutomaticDecompression = DecompressionMethods.GZip;
                },
            };

            using var client = new Kubernetes(config);
        }

        private static async Task<string> ServeResponseAsync(TcpListener listener, bool compress)
        {
            using var connection = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
            using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
            var headers = new StringBuilder();
            string line;
            while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync().ConfigureAwait(false)))
            {
                headers.AppendLine(line);
            }

            var body = Encoding.UTF8.GetBytes("{\"kind\":\"PodList\"}");
            if (compress)
            {
                using var compressed = new MemoryStream();
                using (var gzip = new GZipStream(compressed, CompressionMode.Compress, true))
                {
                    gzip.Write(body, 0, body.Length);
                }

                body = compressed.ToArray();
            }

            var responseHeaders = Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\n" +
                (compress ? "Content-Encoding: gzip\r\n" : "") +
                "Content-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(responseHeaders, 0, responseHeaders.Length).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
            return headers.ToString();
        }
    }
}
