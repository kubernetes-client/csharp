#if NET8_0_OR_GREATER
using System.Text.Json.Serialization.Metadata;
using System.Text.Json.Nodes;
#endif

namespace k8s.Models
{
    public sealed class V1PatchJsonConverter : JsonConverter<V1Patch>
    {
        public override V1Patch Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotImplementedException();
        }

        public override void Write(Utf8JsonWriter writer, V1Patch value, JsonSerializerOptions options)
        {
            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var content = value?.Content;
            if (content is string s)
            {
                writer.WriteRawValue(s);
                return;
            }

#if NET8_0_OR_GREATER
            if (content is JsonNode jsonNode)
            {
                var jsonNodeTypeInfo = options.GetTypeInfo(typeof(JsonNode));
                JsonSerializer.Serialize(writer, jsonNode, jsonNodeTypeInfo);
                return;
            }

            JsonTypeInfo typeInfo;
            try
            {
                typeInfo = options.GetTypeInfo(content.GetType());
            }
            catch (NotSupportedException exception)
            {
                throw new NotSupportedException(
                    $"JSON metadata for patch content type '{content.GetType().FullName}' is not registered. " +
                    "Register a JsonSerializerContext with KubernetesJson.AddJsonOptions or serialize the patch content to a string or JsonNode.",
                    exception);
            }

            JsonSerializer.Serialize(writer, content, typeInfo);
#else
            JsonSerializer.Serialize(writer, content, options);
#endif
        }
    }
}
