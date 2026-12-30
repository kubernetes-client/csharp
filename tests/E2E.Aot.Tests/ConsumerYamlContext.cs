using YamlDotNet.Serialization;

namespace k8s.Tests
{
    [YamlStaticContext]
    [YamlSerializable(typeof(ConsumerResource))]
    internal partial class ConsumerYamlContext : YamlDotNet.Serialization.StaticContext
    {
    }
}
