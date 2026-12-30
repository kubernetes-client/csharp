using YamlDotNet.Serialization;

namespace k8s.KubeConfigModels;

[YamlStaticContext]
[YamlSerializable(typeof(object))]
[YamlSerializable(typeof(NamedExtension))]
public partial class StaticContext : YamlDotNet.Serialization.StaticContext
{
}
