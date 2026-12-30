using System;
using Xunit;

namespace k8s.E2E
{
    public sealed class MinikubeFactAttribute : FactAttribute
    {
        public MinikubeFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("K8S_E2E_MINIKUBE")))
            {
                Skip = "K8S_E2E_MINIKUBE not set";
            }
        }
    }
}
