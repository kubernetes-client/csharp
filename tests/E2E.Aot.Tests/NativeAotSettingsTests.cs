using System;
using System.Text.Json;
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
        public void PatchRejectsContentWithoutGeneratedMetadata()
        {
            var patch = new V1Patch(
                new UnsupportedPatch(),
                V1Patch.PatchType.MergePatch);

            var exception = Assert.Throws<NotSupportedException>(() => KubernetesJson.Serialize(patch));

            Assert.Contains(nameof(UnsupportedPatch), exception.Message);
        }

        private sealed class UnsupportedPatch : KubernetesObject
        {
        }
    }
}
