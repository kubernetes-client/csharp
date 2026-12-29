using k8s.KubeConfigModels;

#if NET8_0_OR_GREATER
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
#endif

namespace k8s
{
    internal static class KubeConfigYaml
    {
#if NET8_0_OR_GREATER
        private static readonly object DeserializerLock = new object();
        private static readonly IDeserializer Deserializer =
            new StaticDeserializerBuilder(new KubeConfigModels.StaticContext())
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .WithTypeConverter(new NamedExtensionConverter())
                .WithTypeMapping<IDictionary<string, object>, Dictionary<string, object>>()
                .WithAttemptingUnquotedStringTypeDeserialization()
                .IgnoreUnmatchedProperties()
                .Build();
#endif

        public static async Task<K8SConfiguration> LoadFromStreamAsync(Stream stream)
        {
#if NET8_0_OR_GREATER
            var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync().ConfigureAwait(false);
            using var yaml = new StringReader(content);
            lock (DeserializerLock)
            {
                return Deserializer.Deserialize<K8SConfiguration>(new MergingParser(new Parser(yaml)));
            }
#else
            return await KubernetesYaml.LoadFromStreamAsync<K8SConfiguration>(stream).ConfigureAwait(false);
#endif
        }

#if NET8_0_OR_GREATER
        [YamlSerializable]
        internal sealed class KubeConfigExtensionData
        {
            public string Name { get; set; }
            public object Extension { get; set; }
        }

        private sealed class NamedExtensionConverter : IYamlTypeConverter
        {
            public bool Accepts(Type type) => type == typeof(NamedExtension);

            public object ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
            {
                var data = (KubeConfigExtensionData)rootDeserializer(typeof(KubeConfigExtensionData));
                return new NamedExtension { Name = data.Name, Extension = data.Extension };
            }

            public void WriteYaml(IEmitter emitter, object value, Type type, ObjectSerializer serializer)
            {
                throw new NotSupportedException();
            }
        }
#endif
    }
}
