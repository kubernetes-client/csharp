using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using k8s.KubeConfigModels;
using k8s.Models;
using Xunit;

namespace k8s.Tests
{
    public class NativeAotSettingsTests
    {
        [Fact]
        public void JsonReflectionIsDisabled()
        {
            Assert.False(JsonSerializer.IsReflectionEnabledByDefault);
        }

        [Fact]
        public void PatchCanSerializeGeneratedModelContent()
        {
            var patch = new V1Patch(
                new V1ObjectMeta { Name = "pod" },
                V1Patch.PatchType.MergePatch);

            var json = KubernetesJson.Serialize(patch);

            Assert.Equal("{\"name\":\"pod\"}", json);
        }

        [Fact]
        public void MetricsModelsHaveGeneratedMetadata()
        {
            using var json = JsonDocument.Parse(
                "{\"apiVersion\":\"metrics.k8s.io/v1beta1\",\"kind\":\"PodMetricsList\",\"items\":[]}");

            var metrics = KubernetesJson.Deserialize<PodMetricsList>(json.RootElement);

            Assert.Equal("metrics.k8s.io/v1beta1", metrics.ApiVersion);
            Assert.Empty(metrics.Items);
        }

        [Fact]
        public void PatchRejectsContentWithoutGeneratedMetadata()
        {
            var patch = new V1Patch(
                new UnsupportedPatch(),
                V1Patch.PatchType.MergePatch);

            var exception = Assert.Throws<NotSupportedException>(() => KubernetesJson.Serialize(patch));

            Assert.Contains(nameof(UnsupportedPatch), exception.Message);
        }

        [Fact]
        public async Task WatcherCanDeserializeGeneratedModel()
        {
            var observed = new TaskCompletionSource<(WatchEventType Type, V1Pod Object)>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            using var reader = new StringReader(
                "{\"type\":\"ADDED\",\"object\":{\"apiVersion\":\"v1\",\"kind\":\"Pod\",\"metadata\":{\"name\":\"pod\"}}}\n");
            using var watcher = new Watcher<V1Pod>(
                () => Task.FromResult<TextReader>(reader),
                (type, pod) => observed.TrySetResult((type, pod)),
                exception => observed.TrySetException(exception));

            var result = await observed.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(WatchEventType.Added, result.Type);
            Assert.Equal("pod", result.Object.Metadata.Name);
        }

        [Fact]
        public void PublicYamlApiSupportsKubeconfigTypes()
        {
            var config = KubernetesYaml.Deserialize<K8SConfiguration>(
                "apiVersion: v1\nkind: Config\ncurrent-context: test\n");

            Assert.Equal("v1", config.ApiVersion);
            Assert.Equal("test", config.CurrentContext);
        }

        [Fact]
        public void PublicYamlApiSupportsConsumerStaticContext()
        {
            var context = new ConsumerYamlContext();
            var yaml = KubernetesYaml.Serialize(
                new ConsumerResource { Name = "custom" },
                context);

            var resource = KubernetesYaml.Deserialize<ConsumerResource>(yaml, context);

            Assert.Equal("custom", resource.Name);
        }

        private sealed class UnsupportedPatch : KubernetesObject
        {
        }
    }
}
