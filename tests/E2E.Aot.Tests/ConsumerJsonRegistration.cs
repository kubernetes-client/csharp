using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;

namespace k8s.Tests
{
    internal static class ConsumerJsonRegistration
    {
        [ModuleInitializer]
        internal static void Register()
        {
            // This simulates application startup because JsonSerializerOptions becomes read-only after first use.
            KubernetesJson.AddJsonOptions(options =>
            {
                options.TypeInfoResolver = JsonTypeInfoResolver.Combine(
                    options.TypeInfoResolver,
                    ConsumerExecCredentialJsonContext.Default);
            });
        }
    }
}
