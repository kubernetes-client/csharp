using k8s.Models;
using YamlDotNet.Serialization;

namespace k8s.Tests
{
    [YamlStaticContext]
    [YamlSerializable(typeof(ConsumerResource))]
    [YamlSerializable(typeof(ConsumerResource.SpecDetails))]
    [YamlSerializable(typeof(ConsumerResource.StatusDetails))]
    [YamlSerializable(typeof(V1ObjectMeta))]
    [YamlSerializable(typeof(V1ManagedFieldsEntry))]
    [YamlSerializable(typeof(V1OwnerReference))]
    internal partial class ConsumerYamlContext : YamlDotNet.Serialization.StaticContext
    {
    }
}
