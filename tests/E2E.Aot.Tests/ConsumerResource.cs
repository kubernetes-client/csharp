using k8s.Models;

namespace k8s.Tests
{
    [KubernetesEntity(
        Group = KubeGroup,
        Kind = KubeKind,
        ApiVersion = KubeApiVersion,
        PluralName = KubePluralName)]
    internal sealed class ConsumerResource : KubernetesObject, IKubernetesObject<V1ObjectMeta>
    {
        public const string KubeGroup = "example.com";
        public const string KubeKind = "ConsumerResource";
        public const string KubeApiVersion = "v1";
        public const string KubePluralName = "consumerresources";

        public ConsumerResource()
        {
            ApiVersion = $"{KubeGroup}/{KubeApiVersion}";
            Kind = KubeKind;
        }

        public V1ObjectMeta Metadata { get; set; }
        public SpecDetails Spec { get; set; }
        public StatusDetails Status { get; set; }

        internal sealed class SpecDetails
        {
            public string DesiredName { get; set; }
        }

        internal sealed class StatusDetails
        {
            public string Phase { get; set; }
        }
    }
}
