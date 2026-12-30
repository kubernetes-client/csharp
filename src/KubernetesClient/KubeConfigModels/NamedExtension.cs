using YamlDotNet.Serialization;

namespace k8s.KubeConfigModels
{
    /// <summary>
    /// <see cref="NamedExtension"/> relates nicknames to extension information
    /// </summary>
    public class NamedExtension
    {
        /// <summary>
        /// Gets or sets the nickname for this extension.
        /// </summary>
        [YamlMember(Alias = "name")]
        public string Name { get; set; }

        /// <summary>
        /// Get or sets the extension information.
        /// </summary>
        /// <remarks>
        /// This value is read from the kubeconfig's YAML <c>extension</c> field. When the corresponding exec
        /// configuration enables <see cref="ExternalExecution.ProvideClusterInfo"/>, it is included in the
        /// plugin's <c>KUBERNETES_EXEC_INFO</c> JSON.
        /// </remarks>
        [YamlMember(Alias = "extension")]
        public object Extension { get; set; }
    }
}
