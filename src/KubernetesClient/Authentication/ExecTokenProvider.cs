using k8s.KubeConfigModels;
using System.Net.Http.Headers;

namespace k8s.Authentication
{
    public class ExecTokenProvider : ITokenProvider
    {
        private readonly ExternalExecution exec;
        private readonly ExecCredentialPluginPolicy policy;
        private readonly ClusterEndpoint cluster;
        private ExecCredentialResponse response;

        public ExecTokenProvider(ExternalExecution exec)
            : this(exec, ExecCredentialPluginPolicy.AllowAll)
        {
        }

        public ExecTokenProvider(ExternalExecution exec, ExecCredentialPluginPolicy policy)
            : this(exec, policy, null)
        {
        }

        public ExecTokenProvider(ExternalExecution exec, ExecCredentialPluginPolicy policy, ClusterEndpoint cluster)
        {
            this.exec = exec;
            this.policy = policy ?? ExecCredentialPluginPolicy.AllowAll;
            this.cluster = cluster;
        }

        private bool NeedsRefresh()
        {
            if (response?.Status == null)
            {
                return true;
            }

            if (response.Status.ExpirationTimestamp == null)
            {
                return false;
            }

            return DateTime.UtcNow.AddSeconds(30) > response.Status.ExpirationTimestamp;
        }

        public async Task<AuthenticationHeaderValue> GetAuthenticationHeaderAsync(CancellationToken cancellationToken)
        {
            if (NeedsRefresh())
            {
                await RefreshToken().ConfigureAwait(false);
            }

            return new AuthenticationHeaderValue("Bearer", response.Status.Token);
        }

        private async Task RefreshToken()
        {
            response =
                await Task.Run(() => KubernetesClientConfiguration.ExecuteExternalCommand(this.exec, policy, this.cluster)).ConfigureAwait(false);
        }
    }
}
