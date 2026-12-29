using System.Text.Json;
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
    }
}
