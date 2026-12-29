using System.Text.Json.Serialization;
using k8s.KubeConfigModels;

namespace k8s.Tests
{
    [JsonSerializable(typeof(ExecCredentialResponse))]
    internal partial class ConsumerExecCredentialJsonContext : JsonSerializerContext
    {
    }
}
