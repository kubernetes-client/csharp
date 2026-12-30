using System.Text.Json.Serialization;

namespace k8s.Tests
{
    internal sealed class ConsumerExecExtension
    {
        [JsonPropertyName("audience")]
        public string Audience { get; set; }
    }
}
