using System.Reflection;
using System.Text.RegularExpressions;

namespace k8s
{
    public static partial class Extensions
    {
        private const string KubernetesNamePattern = "^[a-z0-9-]+$";

        public static KubernetesEntityAttribute GetKubernetesTypeMetadata<T>(this T obj)
            where T : IKubernetesObject
            =>
            obj.GetType().GetKubernetesTypeMetadata();
        public static KubernetesEntityAttribute GetKubernetesTypeMetadata(this Type currentType)
        {
            var attr = currentType.GetCustomAttribute<KubernetesEntityAttribute>();
            if (attr == null)
            {
                throw new InvalidOperationException($"Custom resource must have {nameof(KubernetesEntityAttribute)} applied to it");
            }

            return attr;
        }

        public static T Initialize<T>(this T obj)
            where T : IKubernetesObject
        {
            var metadata = obj.GetKubernetesTypeMetadata();
            obj.ApiVersion = !string.IsNullOrEmpty(metadata.Group) ? $"{metadata.Group}/{metadata.ApiVersion}" : metadata.ApiVersion;
            obj.Kind = metadata.Kind ?? obj.GetType().Name;
            if (obj is IMetadata<V1ObjectMeta> withMetadata && withMetadata.Metadata == null)
            {
                withMetadata.Metadata = new V1ObjectMeta();
            }

            return obj;
        }

#if NET8_0_OR_GREATER
        [GeneratedRegex(KubernetesNamePattern)]
        private static partial Regex KubernetesNameRegex();

        internal static bool IsValidKubernetesName(this string value) => !KubernetesNameRegex().IsMatch(value);
#else
        internal static bool IsValidKubernetesName(this string value) => !Regex.IsMatch(value, KubernetesNamePattern);
#endif
    }
}
