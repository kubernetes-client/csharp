using System.Text;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace k8s
{
    /// <summary>
    /// Utility methods for serializing and deserializing Kubernetes YAML.
    /// </summary>
    public static class KubernetesYaml
    {
        private static readonly KubeConfigModels.StaticContext DefaultContext = new();
        private static readonly IDeserializer Deserializer = CreateDeserializer(DefaultContext, strict: false);
        private static readonly IDeserializer StrictDeserializer = CreateDeserializer(DefaultContext, strict: true);
        private static readonly IValueSerializer Serializer = CreateSerializer(DefaultContext);

        public static async Task<T> LoadFromStreamAsync<T>(Stream stream, bool strict = false)
        {
            return await LoadFromStreamAsync<T>(stream, DefaultContext, strict).ConfigureAwait(false);
        }

        public static async Task<T> LoadFromStreamAsync<T>(
            Stream stream,
            YamlDotNet.Serialization.StaticContext context,
            bool strict = false)
        {
            var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync().ConfigureAwait(false);
            return Deserialize<T>(content, context, strict);
        }

        public static async Task<T> LoadFromFileAsync<T>(string file, bool strict = false)
        {
            return await LoadFromFileAsync<T>(file, DefaultContext, strict).ConfigureAwait(false);
        }

        public static async Task<T> LoadFromFileAsync<T>(
            string file,
            YamlDotNet.Serialization.StaticContext context,
            bool strict = false)
        {
            using var stream = File.OpenRead(file);
            return await LoadFromStreamAsync<T>(stream, context, strict).ConfigureAwait(false);
        }

        [Obsolete("use Deserialize")]
        public static T LoadFromString<T>(string content, bool strict = false)
        {
            return Deserialize<T>(content, strict);
        }

        [Obsolete("use Serialize")]
        public static string SaveToString<T>(T value)
        {
            return Serialize(value);
        }

        public static TValue Deserialize<TValue>(string yaml, bool strict = false)
        {
            using var reader = new StringReader(yaml);
            return (strict ? StrictDeserializer : Deserializer)
                .Deserialize<TValue>(new MergingParser(new Parser(reader)));
        }

        public static TValue Deserialize<TValue>(
            string yaml,
            YamlDotNet.Serialization.StaticContext context,
            bool strict = false)
        {
            using var reader = new StringReader(yaml);
            return CreateDeserializer(context, strict)
                .Deserialize<TValue>(new MergingParser(new Parser(reader)));
        }

        public static TValue Deserialize<TValue>(Stream yaml, bool strict = false)
        {
            using var reader = new StreamReader(yaml);
            return (strict ? StrictDeserializer : Deserializer)
                .Deserialize<TValue>(new MergingParser(new Parser(reader)));
        }

        public static TValue Deserialize<TValue>(
            Stream yaml,
            YamlDotNet.Serialization.StaticContext context,
            bool strict = false)
        {
            using var reader = new StreamReader(yaml);
            return CreateDeserializer(context, strict)
                .Deserialize<TValue>(new MergingParser(new Parser(reader)));
        }

        public static string SerializeAll(IEnumerable<object> values)
        {
            return SerializeAll(values, Serializer);
        }

        public static string SerializeAll(
            IEnumerable<object> values,
            YamlDotNet.Serialization.StaticContext context)
        {
            return SerializeAll(values, CreateSerializer(context));
        }

        private static string SerializeAll(IEnumerable<object> values, IValueSerializer serializer)
        {
            if (values == null)
            {
                return string.Empty;
            }

            var stringBuilder = new StringBuilder();
            var writer = new StringWriter(stringBuilder);
            var emitter = new Emitter(writer);
            emitter.Emit(new StreamStart());

            foreach (var value in values)
            {
                if (value != null)
                {
                    emitter.Emit(new DocumentStart());
                    serializer.SerializeValue(emitter, value, value.GetType());
                    emitter.Emit(new DocumentEnd(true));
                }
            }

            return stringBuilder.ToString();
        }

        public static string Serialize(object value)
        {
            return Serialize(value, Serializer);
        }

        public static string Serialize(object value, YamlDotNet.Serialization.StaticContext context)
        {
            return Serialize(value, CreateSerializer(context));
        }

        private static string Serialize(object value, IValueSerializer serializer)
        {
            if (value == null)
            {
                return string.Empty;
            }

            var stringBuilder = new StringBuilder();
            var writer = new StringWriter(stringBuilder);
            var emitter = new Emitter(writer);
            emitter.Emit(new StreamStart());
            emitter.Emit(new DocumentStart());
            serializer.SerializeValue(emitter, value, value.GetType());
            return stringBuilder.ToString();
        }

        private static IDeserializer CreateDeserializer(
            YamlDotNet.Serialization.StaticContext context,
            bool strict)
        {
            var builder = new StaticDeserializerBuilder(context)
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .WithTypeConverter(new IntOrStringYamlConverter())
                .WithTypeConverter(new ByteArrayStringYamlConverter())
                .WithTypeConverter(new ResourceQuantityYamlConverter())
                .WithTypeConverter(new KubernetesDateTimeYamlConverter())
                .WithTypeConverter(new KubernetesDateTimeOffsetYamlConverter())
                .WithAttemptingUnquotedStringTypeDeserialization();

            return strict
                ? builder.WithDuplicateKeyChecking().Build()
                : builder.IgnoreUnmatchedProperties().Build();
        }

        private static IValueSerializer CreateSerializer(YamlDotNet.Serialization.StaticContext context)
        {
            return new StaticSerializerBuilder(context)
                .DisableAliases()
                .WithNamingConvention(CamelCaseNamingConvention.Instance)
                .WithTypeConverter(new IntOrStringYamlConverter())
                .WithTypeConverter(new ByteArrayStringYamlConverter())
                .WithTypeConverter(new ResourceQuantityYamlConverter())
                .WithTypeConverter(new KubernetesDateTimeYamlConverter())
                .WithTypeConverter(new KubernetesDateTimeOffsetYamlConverter())
                .WithEventEmitter(e => new StringQuotingEmitter(e))
                .WithEventEmitter(e => new FloatEmitter(e))
                .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
                .BuildValueSerializer();
        }

        private sealed class ByteArrayStringYamlConverter : IYamlTypeConverter
        {
            public bool Accepts(Type type)
            {
                return type == typeof(byte[]);
            }

            public object ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
            {
                if (parser?.Current is Scalar scalar)
                {
                    try
                    {
                        return string.IsNullOrEmpty(scalar.Value)
                            ? null
                            : Convert.FromBase64String(scalar.Value);
                    }
                    finally
                    {
                        parser.MoveNext();
                    }
                }

                throw new InvalidOperationException(parser.Current?.ToString());
            }

            public void WriteYaml(IEmitter emitter, object value, Type type, ObjectSerializer serializer)
            {
                emitter.Emit(value == null
                    ? new Scalar(string.Empty)
                    : new Scalar(Convert.ToBase64String((byte[])value)));
            }
        }
    }
}
