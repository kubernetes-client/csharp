using k8s.Authentication;
using k8s.Exceptions;
using k8s.KubeConfigModels;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;

namespace k8s
{
    public partial class KubernetesClientConfiguration
    {
        internal const string ExecExtensionName = "client.authentication.k8s.io/exec";

        private ExecCredentialPluginPolicy execCredentialPluginPolicy = ExecCredentialPluginPolicy.AllowAll;

        /// <summary>
        ///     kubeconfig Default Location
        /// </summary>
        public static readonly string KubeConfigDefaultLocation =
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? @"\", @".kube\config")
                : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "/", ".kube/config");

        /// <summary>
        ///     Gets CurrentContext
        /// </summary>
        public string CurrentContext { get; private set; }

        // For testing
        internal static string KubeConfigEnvironmentVariable { get; set; } = "KUBECONFIG";

        /// <summary>
        ///     Exec process timeout
        /// </summary>
        public static TimeSpan ExecTimeout { get; set; } = TimeSpan.FromMinutes(2);

        /// <summary>
        ///     Exec process Standard Errors
        /// </summary>
        public static event EventHandler<DataReceivedEventArgs> ExecStdError;

        /// <inheritdoc cref="BuildDefaultConfig(ExecCredentialPluginPolicy)"/>
        public static KubernetesClientConfiguration BuildDefaultConfig()
            => BuildDefaultConfig(ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        ///     Initializes a new instance of the <see cref="KubernetesClientConfiguration" /> from default locations
        ///     If the KUBECONFIG environment variable is set, then that will be used.
        ///     Next, it looks for a config file at <see cref="KubeConfigDefaultLocation"/>.
        ///     Then, it checks whether it is executing inside a cluster and will use <see cref="InClusterConfig()" />.
        ///     Finally, if nothing else exists, it creates a default config with localhost:8080 as host.
        /// </summary>
        /// <remarks>
        ///     If multiple kubeconfig files are specified in the KUBECONFIG environment variable,
        ///     merges the files, where first occurrence wins. See https://kubernetes.io/docs/concepts/configuration/organize-cluster-access-kubeconfig/#merging-kubeconfig-files.
        /// </remarks>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        public static KubernetesClientConfiguration BuildDefaultConfig(ExecCredentialPluginPolicy execCredentialPluginPolicy)
        {
            var kubeconfig = Environment.GetEnvironmentVariable(KubeConfigEnvironmentVariable);
            if (kubeconfig != null)
            {
                var configList = kubeconfig.Split(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':')
                    .Select((s) => new FileInfo(s.Trim('"')));
                var k8sConfig = LoadKubeConfig(configList.ToArray());
                return BuildConfigFromConfigObject(k8sConfig, execCredentialPluginPolicy: execCredentialPluginPolicy);
            }

            if (File.Exists(KubeConfigDefaultLocation))
            {
                return BuildConfigFromConfigFile(KubeConfigDefaultLocation, execCredentialPluginPolicy: execCredentialPluginPolicy);
            }

            if (IsInCluster())
            {
                return InClusterConfig();
            }

            var config = new KubernetesClientConfiguration
            {
                Host = "http://localhost:8080",
            };

            return config;
        }

        /// <inheritdoc cref="BuildConfigFromConfigFile(string, string, string, bool, ExecCredentialPluginPolicy)"/>
        public static KubernetesClientConfiguration BuildConfigFromConfigFile(
            string kubeconfigPath, string currentContext, string masterUrl, bool useRelativePaths)
            => BuildConfigFromConfigFile(kubeconfigPath, currentContext, masterUrl, useRelativePaths, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        ///     Initializes a new instance of the <see cref="KubernetesClientConfiguration" /> from config file
        /// </summary>
        /// <param name="kubeconfigPath">Explicit file path to kubeconfig. Set to null to use the default file path</param>
        /// <param name="currentContext">override the context in config file, set null if do not want to override</param>
        /// <param name="masterUrl">kube api server endpoint</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        public static KubernetesClientConfiguration BuildConfigFromConfigFile(
            string kubeconfigPath = null,
            string currentContext = null, string masterUrl = null, bool useRelativePaths = true,
            ExecCredentialPluginPolicy execCredentialPluginPolicy = null)
        {
            return BuildConfigFromConfigFile(new FileInfo(kubeconfigPath ?? KubeConfigDefaultLocation), currentContext,
                masterUrl, useRelativePaths, execCredentialPluginPolicy);
        }

        /// <inheritdoc cref="BuildConfigFromConfigFile(FileInfo, string, string, bool, ExecCredentialPluginPolicy)"/>
        public static KubernetesClientConfiguration BuildConfigFromConfigFile(
            FileInfo kubeconfig, string currentContext, string masterUrl, bool useRelativePaths)
            => BuildConfigFromConfigFile(kubeconfig, currentContext, masterUrl, useRelativePaths, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        /// Initializes a new instance of the <see cref="KubernetesClientConfiguration" /> from config file
        /// </summary>
        /// <param name="kubeconfig">Fileinfo of the kubeconfig, cannot be null</param>
        /// <param name="currentContext">override the context in config file, set null if do not want to override</param>
        /// <param name="masterUrl">override the kube api server endpoint, set null if do not want to override</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        public static KubernetesClientConfiguration BuildConfigFromConfigFile(
            FileInfo kubeconfig,
            string currentContext = null, string masterUrl = null, bool useRelativePaths = true,
            ExecCredentialPluginPolicy execCredentialPluginPolicy = null)
        {
            return BuildConfigFromConfigFileAsync(kubeconfig, currentContext, masterUrl, useRelativePaths, execCredentialPluginPolicy).GetAwaiter()
                .GetResult();
        }

        /// <inheritdoc cref="BuildConfigFromConfigFileAsync(FileInfo, string, string, bool, ExecCredentialPluginPolicy)"/>
        public static Task<KubernetesClientConfiguration> BuildConfigFromConfigFileAsync(
            FileInfo kubeconfig, string currentContext, string masterUrl, bool useRelativePaths)
            => BuildConfigFromConfigFileAsync(kubeconfig, currentContext, masterUrl, useRelativePaths, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        /// Initializes a new instance of the <see cref="KubernetesClientConfiguration" /> from config file
        /// </summary>
        /// <param name="kubeconfig">Fileinfo of the kubeconfig, cannot be null</param>
        /// <param name="currentContext">override the context in config file, set null if do not want to override</param>
        /// <param name="masterUrl">override the kube api server endpoint, set null if do not want to override</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        public static async Task<KubernetesClientConfiguration> BuildConfigFromConfigFileAsync(
            FileInfo kubeconfig,
            string currentContext = null, string masterUrl = null, bool useRelativePaths = true,
            ExecCredentialPluginPolicy execCredentialPluginPolicy = null)
        {
            if (kubeconfig == null)
            {
                throw new NullReferenceException(nameof(kubeconfig));
            }

            var k8SConfig = await LoadKubeConfigAsync(kubeconfig, useRelativePaths).ConfigureAwait(false);
            var k8SConfiguration = GetKubernetesClientConfiguration(currentContext, masterUrl, k8SConfig, execCredentialPluginPolicy);

            return k8SConfiguration;
        }

        /// <inheritdoc cref="BuildConfigFromConfigFile(Stream, string, string, ExecCredentialPluginPolicy)"/>
        public static KubernetesClientConfiguration BuildConfigFromConfigFile(
            Stream kubeconfig, string currentContext, string masterUrl)
            => BuildConfigFromConfigFile(kubeconfig, currentContext, masterUrl, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        /// Initializes a new instance of the <see cref="KubernetesClientConfiguration" /> from config file
        /// </summary>
        /// <param name="kubeconfig">Stream of the kubeconfig, cannot be null</param>
        /// <param name="currentContext">Override the current context in config, set null if do not want to override</param>
        /// <param name="masterUrl">Override the Kubernetes API server endpoint, set null if do not want to override</param>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        public static KubernetesClientConfiguration BuildConfigFromConfigFile(
            Stream kubeconfig,
            string currentContext = null, string masterUrl = null,
            ExecCredentialPluginPolicy execCredentialPluginPolicy = null)
        {
            return BuildConfigFromConfigFileAsync(kubeconfig, currentContext, masterUrl, execCredentialPluginPolicy).GetAwaiter().GetResult();
        }

        /// <inheritdoc cref="BuildConfigFromConfigFileAsync(Stream, string, string, ExecCredentialPluginPolicy)"/>
        public static Task<KubernetesClientConfiguration> BuildConfigFromConfigFileAsync(
            Stream kubeconfig, string currentContext, string masterUrl)
            => BuildConfigFromConfigFileAsync(kubeconfig, currentContext, masterUrl, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        /// Initializes a new instance of the <see cref="KubernetesClientConfiguration" /> from config file
        /// </summary>
        /// <param name="kubeconfig">Stream of the kubeconfig, cannot be null</param>
        /// <param name="currentContext">Override the current context in config, set null if do not want to override</param>
        /// <param name="masterUrl">Override the Kubernetes API server endpoint, set null if do not want to override</param>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        public static async Task<KubernetesClientConfiguration> BuildConfigFromConfigFileAsync(
            Stream kubeconfig,
            string currentContext = null, string masterUrl = null,
            ExecCredentialPluginPolicy execCredentialPluginPolicy = null)
        {
            if (kubeconfig == null)
            {
                throw new NullReferenceException(nameof(kubeconfig));
            }

            if (!kubeconfig.CanSeek)
            {
                throw new Exception("Stream don't support seeking!");
            }

            kubeconfig.Position = 0;

            var k8SConfig = await KubeConfigYaml.LoadFromStreamAsync(kubeconfig).ConfigureAwait(false);
            var k8SConfiguration = GetKubernetesClientConfiguration(currentContext, masterUrl, k8SConfig, execCredentialPluginPolicy);

            return k8SConfiguration;
        }

        /// <inheritdoc cref="BuildConfigFromConfigObject(K8SConfiguration, string, string, ExecCredentialPluginPolicy)"/>
        public static KubernetesClientConfiguration BuildConfigFromConfigObject(
            K8SConfiguration k8SConfig, string currentContext, string masterUrl)
            => BuildConfigFromConfigObject(k8SConfig, currentContext, masterUrl, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        /// Initializes a new instance of <see cref="KubernetesClientConfiguration"/> from pre-loaded config object.
        /// </summary>
        /// <param name="k8SConfig">A <see cref="K8SConfiguration"/>, for example loaded from <see cref="LoadKubeConfigAsync(string, bool)" /></param>
        /// <param name="currentContext">Override the current context in config, set null if do not want to override</param>
        /// <param name="masterUrl">Override the Kubernetes API server endpoint, set null if do not want to override</param>
        /// <param name="execCredentialPluginPolicy">Application policy for exec plugins. Null allows all plugins.</param>
        /// <returns>Instance of the<see cref="KubernetesClientConfiguration"/> class</returns>
        public static KubernetesClientConfiguration BuildConfigFromConfigObject(
            K8SConfiguration k8SConfig,
            string currentContext = null, string masterUrl = null,
            ExecCredentialPluginPolicy execCredentialPluginPolicy = null)
            => GetKubernetesClientConfiguration(currentContext, masterUrl, k8SConfig, execCredentialPluginPolicy);

        private static KubernetesClientConfiguration GetKubernetesClientConfiguration(
            string currentContext,
            string masterUrl, K8SConfiguration k8SConfig, ExecCredentialPluginPolicy execCredentialPluginPolicy)
        {
            if (k8SConfig == null)
            {
                throw new ArgumentNullException(nameof(k8SConfig));
            }

            var k8SConfiguration = new KubernetesClientConfiguration
            {
                execCredentialPluginPolicy = execCredentialPluginPolicy ?? ExecCredentialPluginPolicy.AllowAll,
            };

            currentContext = currentContext ?? k8SConfig.CurrentContext;
            // only init context if context is set
            if (currentContext != null)
            {
                k8SConfiguration.InitializeContext(k8SConfig, currentContext);
            }

            if (!string.IsNullOrWhiteSpace(masterUrl))
            {
                k8SConfiguration.Host = masterUrl;
            }

            if (string.IsNullOrWhiteSpace(k8SConfiguration.Host))
            {
                throw new KubeConfigException("Cannot infer server host url either from context or masterUrl");
            }

            return k8SConfiguration;
        }

        /// <summary>
        ///     Validates and Initializes Client Configuration
        /// </summary>
        /// <param name="k8SConfig">Kubernetes Configuration</param>
        /// <param name="currentContext">Current Context</param>
        private void InitializeContext(K8SConfiguration k8SConfig, string currentContext)
        {
            // current context
            var activeContext =
                k8SConfig.Contexts.FirstOrDefault(
                    c => c.Name.Equals(currentContext, StringComparison.OrdinalIgnoreCase));
            if (activeContext == null)
            {
                throw new KubeConfigException($"CurrentContext: {currentContext} not found in contexts in kubeconfig");
            }

            if (string.IsNullOrEmpty(activeContext.ContextDetails?.Cluster))
            {
                // This serves as validation for any of the properties of ContextDetails being set.
                // Other locations in code assume that ContextDetails is non-null.
                throw new KubeConfigException($"Cluster not set for context `{currentContext}` in kubeconfig");
            }

            CurrentContext = activeContext.Name;

            // cluster
            SetClusterDetails(k8SConfig, activeContext);

            // user
            SetUserDetails(k8SConfig, activeContext);

            // namespace
            Namespace = activeContext.ContextDetails?.Namespace;
        }

        private void SetClusterDetails(K8SConfiguration k8SConfig, Context activeContext)
        {
            var clusterDetails =
                k8SConfig.Clusters.FirstOrDefault(c => c.Name.Equals(
                    activeContext.ContextDetails.Cluster,
                    StringComparison.OrdinalIgnoreCase));

            if (clusterDetails?.ClusterEndpoint == null)
            {
                throw new KubeConfigException($"Cluster not found for context `{activeContext}` in kubeconfig");
            }

            if (string.IsNullOrWhiteSpace(clusterDetails.ClusterEndpoint.Server))
            {
                throw new KubeConfigException($"Server not found for current-context `{activeContext}` in kubeconfig");
            }

            Host = clusterDetails.ClusterEndpoint.Server;
            SkipTlsVerify = clusterDetails.ClusterEndpoint.SkipTlsVerify;
            DisableCompression = clusterDetails.ClusterEndpoint.DisableCompression;
            TlsServerName = clusterDetails.ClusterEndpoint.TlsServerName;

            if (!Uri.TryCreate(Host, UriKind.Absolute, out var uri))
            {
                throw new KubeConfigException($"Bad server host URL `{Host}` (cannot be parsed)");
            }

            if (IPAddress.TryParse(uri.Host, out var ipAddress))
            {
                if (IPAddress.Equals(IPAddress.Any, ipAddress))
                {
                    var builder = new UriBuilder(Host)
                    {
                        Host = $"{IPAddress.Loopback}",
                    };
                    Host = builder.ToString();
                }
                else if (IPAddress.Equals(IPAddress.IPv6Any, ipAddress))
                {
                    var builder = new UriBuilder(Host)
                    {
                        Host = $"{IPAddress.IPv6Loopback}",
                    };
                    Host = builder.ToString();
                }
            }

            if (uri.Scheme == "https")
            {
                if (!string.IsNullOrEmpty(clusterDetails.ClusterEndpoint.CertificateAuthorityData))
                {
                    CertificateAuthorityData = clusterDetails.ClusterEndpoint.CertificateAuthorityData;
                    SslCaCerts = LoadCertificateAuthority(Convert.FromBase64String(CertificateAuthorityData));
                }
                else if (!string.IsNullOrEmpty(clusterDetails.ClusterEndpoint.CertificateAuthority))
                {
                    byte[] caBytes;
                    using (var stream = FileSystem.Current.OpenRead(GetFullPath(k8SConfig, clusterDetails.ClusterEndpoint.CertificateAuthority)))
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        caBytes = buffer.ToArray();
                    }

                    CertificateAuthorityData = Convert.ToBase64String(caBytes);
                    SslCaCerts = LoadCertificateAuthority(caBytes);
                }
            }
        }

        private static X509Certificate2Collection LoadCertificateAuthority(byte[] data)
        {
            var text = Encoding.UTF8.GetString(data);
            if (text.IndexOf("-----BEGIN CERTIFICATE-----", StringComparison.Ordinal) >= 0)
            {
                return CertUtils.LoadFromPemText(text);
            }

#if NET9_0_OR_GREATER
            return new X509Certificate2Collection(X509CertificateLoader.LoadCertificate(data));
#else
            return new X509Certificate2Collection(new X509Certificate2(data));
#endif
        }

        private void SetUserDetails(K8SConfiguration k8SConfig, Context activeContext)
        {
            if (string.IsNullOrWhiteSpace(activeContext.ContextDetails.User))
            {
                return;
            }

            var userDetails = k8SConfig.Users.FirstOrDefault(c => c.Name.Equals(
                activeContext.ContextDetails.User,
                StringComparison.OrdinalIgnoreCase));

            if (userDetails == null)
            {
                throw new KubeConfigException($"User not found for context {activeContext.Name} in kubeconfig");
            }

            if (userDetails.UserCredentials == null)
            {
                throw new KubeConfigException($"User credentials not found for user: {userDetails.Name} in kubeconfig");
            }

            var userCredentialsFound = false;

            // Basic and bearer tokens are mutually exclusive
            if (!string.IsNullOrWhiteSpace(userDetails.UserCredentials.Token))
            {
                AccessToken = userDetails.UserCredentials.Token;
                userCredentialsFound = true;
            }
            else if (!string.IsNullOrWhiteSpace(userDetails.UserCredentials.UserName) &&
                     !string.IsNullOrWhiteSpace(userDetails.UserCredentials.Password))
            {
                Username = userDetails.UserCredentials.UserName;
                Password = userDetails.UserCredentials.Password;
                userCredentialsFound = true;
            }

            // Token and cert based auth can co-exist
            if (!string.IsNullOrWhiteSpace(userDetails.UserCredentials.ClientCertificateData) &&
                !string.IsNullOrWhiteSpace(userDetails.UserCredentials.ClientKeyData))
            {
                ClientCertificateData = userDetails.UserCredentials.ClientCertificateData;
                ClientCertificateKeyData = userDetails.UserCredentials.ClientKeyData;
                userCredentialsFound = true;
            }

            if (!string.IsNullOrWhiteSpace(userDetails.UserCredentials.ClientCertificate) &&
                !string.IsNullOrWhiteSpace(userDetails.UserCredentials.ClientKey))
            {
                ClientCertificateFilePath = GetFullPath(k8SConfig, userDetails.UserCredentials.ClientCertificate);
                ClientKeyFilePath = GetFullPath(k8SConfig, userDetails.UserCredentials.ClientKey);
                userCredentialsFound = true;
            }

            if (userDetails.UserCredentials.AuthProvider != null)
            {
                if (userDetails.UserCredentials.AuthProvider.Config != null
                    && (userDetails.UserCredentials.AuthProvider.Config.ContainsKey("access-token")
                        || userDetails.UserCredentials.AuthProvider.Config.ContainsKey("id-token")))
                {
                    switch (userDetails.UserCredentials.AuthProvider.Name)
                    {
                        case "azure":
                            throw new Exception("Please use the https://github.com/Azure/kubelogin credential plugin instead. See https://kubernetes.io/docs/reference/access-authn-authz/authentication/#client-go-credential-plugins for further details`");

                        case "gcp":
                            throw new Exception("Please use the \"gke-gcloud-auth-plugin\" credential plugin instead. See https://cloud.google.com/blog/products/containers-kubernetes/kubectl-auth-changes-in-gke for further details");

                        case "oidc":
                            {
                                var config = userDetails.UserCredentials.AuthProvider.Config;
                                AccessToken = config["id-token"];
                                if (config.ContainsKey("client-id")
                                    && config.ContainsKey("idp-issuer-url")
                                    && config.ContainsKey("id-token")
                                    && config.ContainsKey("refresh-token"))
                                {
                                    string clientId = config["client-id"];
                                    string clientSecret = config.ContainsKey("client-secret") ? config["client-secret"] : null;
                                    string idpIssuerUrl = config["idp-issuer-url"];
                                    string idToken = config["id-token"];
                                    string refreshToken = config["refresh-token"];

                                    TokenProvider = new OidcTokenProvider(clientId, clientSecret, idpIssuerUrl, idToken, refreshToken);

                                    userCredentialsFound = true;
                                }

                                break;
                            }
                    }
                }
            }

            if (userDetails.UserCredentials.ExternalExecution != null)
            {
                if (string.IsNullOrWhiteSpace(userDetails.UserCredentials.ExternalExecution.Command))
                {
                    throw new KubeConfigException(
                        "External command execution to receive user credentials must include a command to execute");
                }

                if (string.IsNullOrWhiteSpace(userDetails.UserCredentials.ExternalExecution.ApiVersion))
                {
                    throw new KubeConfigException("External command execution missing ApiVersion key");
                }

                ClusterEndpoint clusterEndpoint = null;
                if (userDetails.UserCredentials.ExternalExecution.ProvideClusterInfo)
                {
                    var clusterDetails = k8SConfig.Clusters.FirstOrDefault(c => c.Name.Equals(
                        activeContext.ContextDetails.Cluster,
                        StringComparison.OrdinalIgnoreCase));
                    var rawCluster = clusterDetails?.ClusterEndpoint;

                    clusterEndpoint = new ClusterEndpoint
                    {
                        Server = this.Host,
                        SkipTlsVerify = this.SkipTlsVerify,
                        DisableCompression = this.DisableCompression,
                        TlsServerName = this.TlsServerName,
                        CertificateAuthorityData = this.CertificateAuthorityData,
                        Extensions = rawCluster?.Extensions,
                    };
                }

                var response = ExecuteExternalCommand(userDetails.UserCredentials.ExternalExecution, execCredentialPluginPolicy, clusterEndpoint);
                AccessToken = response.Status.Token;
                // When reading ClientCertificateData from a config file it will be base64 encoded, and code later in the system (see CertUtils.GeneratePfx)
                // expects ClientCertificateData and ClientCertificateKeyData to be base64 encoded because of this. However the string returned by external
                // auth providers is the raw certificate and key PEM text, so we need to take that and base64 encoded it here so it can be decoded later.
                ClientCertificateData = response.Status.ClientCertificateData == null ? null : Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(response.Status.ClientCertificateData));
                ClientCertificateKeyData = response.Status.ClientKeyData == null ? null : Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(response.Status.ClientKeyData));

                userCredentialsFound = true;

                // TODO: support client certificates here too.
                if (AccessToken != null)
                {
                    TokenProvider = new ExecTokenProvider(userDetails.UserCredentials.ExternalExecution, execCredentialPluginPolicy, clusterEndpoint);
                }
            }

            if (!userCredentialsFound)
            {
                throw new KubeConfigException(
                    $"User: {userDetails.Name} does not have appropriate auth credentials in kubeconfig");
            }
        }

        /// <summary>
        /// Converts a resolved <see cref="ClusterEndpoint"/> into the
        /// <c>spec.cluster</c> JSON representation defined by the exec credential plugin
        /// protocol (client.authentication.k8s.io/v1).
        /// </summary>
        /// <param name="cluster">The resolved cluster endpoint. May be null.</param>
        /// <returns>The <c>spec.cluster</c> JSON object, or <c>null</c> if <paramref name="cluster"/> is <c>null</c>.</returns>
        /// <seealso href="https://kubernetes.io/docs/reference/config-api/client-authentication.v1/#Cluster"/>
        internal static JsonNode ToExecClusterInfo(ClusterEndpoint cluster)
        {
            if (cluster == null)
            {
                return null;
            }

            var node = new JsonObject
            {
                ["server"] = cluster.Server,
            };

            if (cluster.SkipTlsVerify)
            {
                node["insecure-skip-tls-verify"] = true;
            }

            if (cluster.DisableCompression)
            {
                node["disable-compression"] = true;
            }

            if (!string.IsNullOrEmpty(cluster.CertificateAuthorityData))
            {
                node["certificate-authority-data"] = cluster.CertificateAuthorityData;
            }

            if (!string.IsNullOrEmpty(cluster.TlsServerName))
            {
                node["tls-server-name"] = cluster.TlsServerName;
            }

            var execExtension = cluster.Extensions?
                .FirstOrDefault(e => e.Name == ExecExtensionName);
            if (execExtension != null)
            {
                object extConfig = execExtension.Extension;
                if (extConfig != null)
                {
                    if (extConfig is JsonNode jsonNode)
                    {
                        node["config"] = jsonNode.DeepClone();
                    }
                    else
                    {
#if NET8_0_OR_GREATER
                        try
                        {
                            var typeInfo = KubernetesJson.JsonSerializerOptions.GetTypeInfo(extConfig.GetType());
                            node["config"] = JsonSerializer.SerializeToNode(extConfig, typeInfo);
                        }
                        catch (NotSupportedException exception)
                        {
                            throw new NotSupportedException(
                                $"JSON metadata for kubeconfig extension type '{extConfig.GetType().FullName}' is not registered. " +
                                "Register a JsonSerializerContext with KubernetesJson.AddJsonOptions or use a supported dictionary or JsonNode value.",
                                exception);
                        }
#else
                        node["config"] = JsonSerializer.SerializeToNode(extConfig);
#endif
                    }
                }
            }

            return node;
        }

        public static Process CreateRunnableExternalProcess(ExternalExecution config, EventHandler<DataReceivedEventArgs> captureStdError = null)
            => CreateRunnableExternalProcess(config, captureStdError, null);

        public static Process CreateRunnableExternalProcess(ExternalExecution config, EventHandler<DataReceivedEventArgs> captureStdError, ClusterEndpoint cluster)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var spec = new JsonObject { ["interactive"] = Environment.UserInteractive };
            if (config.ProvideClusterInfo)
            {
                var clusterNode = ToExecClusterInfo(cluster);
                if (clusterNode != null)
                {
                    spec["cluster"] = clusterNode;
                }
            }

            var execInfo = new JsonObject
            {
                ["apiVersion"] = config.ApiVersion,
                ["kind"] = "ExecCredentials",
                ["spec"] = spec,
            };

            var process = new Process();

            process.StartInfo.EnvironmentVariables.Add("KUBERNETES_EXEC_INFO", execInfo.ToJsonString());
            if (config.EnvironmentVariables != null)
            {
                foreach (var configEnvironmentVariable in config.EnvironmentVariables)
                {
                    if (configEnvironmentVariable.ContainsKey("name") && configEnvironmentVariable.ContainsKey("value"))
                    {
                        var name = configEnvironmentVariable["name"];
                        process.StartInfo.EnvironmentVariables[name] = configEnvironmentVariable["value"];
                    }
                    else
                    {
                        var badVariable = string.Join(",", configEnvironmentVariable.Select(x => $"{x.Key}={x.Value}"));
                        throw new KubeConfigException($"Invalid environment variable defined: {badVariable}");
                    }
                }
            }

            process.StartInfo.FileName = config.Command;
            if (config.Arguments != null)
            {
                process.StartInfo.Arguments = string.Join(" ", config.Arguments);
            }

            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = captureStdError != null;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;

            return process;
        }

        /// <summary>
        /// Implementation of the proposal for out-of-tree client
        /// authentication providers as described here --
        /// https://github.com/kubernetes/community/blob/master/contributors/design-proposals/auth/kubectl-exec-plugins.md
        /// Took inspiration from python exec_provider.py --
        /// https://github.com/kubernetes-client/python-base/blob/master/config/exec_provider.py
        /// </summary>
        /// <param name="config">The external command execution configuration</param>
        /// <returns>
        /// The token, client certificate data, and the client key data received from the external command execution
        /// </returns>
        public static ExecCredentialResponse ExecuteExternalCommand(ExternalExecution config)
            => ExecuteExternalCommand(config, ExecCredentialPluginPolicy.AllowAll);

        /// <summary>
        /// Executes a credential plugin only if permitted by the application policy.
        /// </summary>
        /// <param name="config">The external command execution configuration.</param>
        /// <param name="execCredentialPluginPolicy">Application policy. Null allows all plugins.</param>
        /// <returns>The credentials returned by the plugin.</returns>
        public static ExecCredentialResponse ExecuteExternalCommand(ExternalExecution config, ExecCredentialPluginPolicy execCredentialPluginPolicy)
            => ExecuteExternalCommand(config, execCredentialPluginPolicy, null);

        /// <summary>
        /// Executes a credential plugin only if permitted by the application policy, passing cluster info to it when provided.
        /// </summary>
        /// <param name="config">The external command execution configuration.</param>
        /// <param name="execCredentialPluginPolicy">Application policy. Null allows all plugins.</param>
        /// <param name="cluster">Cluster info sent to the plugin as <c>spec.cluster</c> when <see cref="ExternalExecution.ProvideClusterInfo"/> is set. May be null.</param>
        /// <returns>The credentials returned by the plugin.</returns>
        public static ExecCredentialResponse ExecuteExternalCommand(ExternalExecution config, ExecCredentialPluginPolicy execCredentialPluginPolicy, ClusterEndpoint cluster)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var policy = execCredentialPluginPolicy ?? ExecCredentialPluginPolicy.AllowAll;
            policy.Validate(config.Command, config);
            var captureStdError = ExecStdError;
            var process = CreateRunnableExternalProcess(config, captureStdError, cluster);

            process.StartInfo.FileName = policy.Validate(process.StartInfo.FileName, config);
            try
            {
                process.Start();
                if (captureStdError != null)
                {
                    process.ErrorDataReceived += captureStdError.Invoke;
                    process.BeginErrorReadLine();
                }
            }
            catch (Exception ex)
            {
                throw new KubeConfigException($"external exec failed due to: {ex.Message}");
            }

            try
            {
                var output = new StringBuilder();
                process.OutputDataReceived += (_, args) =>
                {
                    if (args.Data != null)
                    {
                        output.Append(args.Data);
                    }
                };
                process.BeginOutputReadLine();

                if (!process.WaitForExit((int)ExecTimeout.TotalMilliseconds))
                {
                    throw new KubeConfigException("external exec failed due to timeout");
                }

                // Force flush the output buffer to avoid case of missing data
                process.WaitForExit();

                var responseObject = KubernetesJson.Deserialize<ExecCredentialResponse>(output.ToString());

                if (responseObject == null || responseObject.ApiVersion != config.ApiVersion)
                {
                    throw new KubeConfigException(
                        $"external exec failed because api version {responseObject?.ApiVersion} does not match {config.ApiVersion}");
                }

                if (responseObject.Status?.IsValid() == true)
                {
                    return responseObject;
                }

                throw new KubeConfigException($"external exec failed missing token or clientCertificateData field in plugin output");
            }
            catch (JsonException ex)
            {
                throw new KubeConfigException($"external exec failed due to failed deserialization process: {ex}");
            }
            catch (Exception ex)
            {
                throw new KubeConfigException($"external exec failed due to uncaught exception: {ex}");
            }
        }

        /// <summary>
        ///     Loads entire Kube Config from default or explicit file path
        /// </summary>
        /// <param name="kubeconfigPath">Explicit file path to kubeconfig. Set to null to use the default file path</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        public static async Task<K8SConfiguration> LoadKubeConfigAsync(
            string kubeconfigPath = null,
            bool useRelativePaths = true)
        {
            var fileInfo = new FileInfo(kubeconfigPath ?? KubeConfigDefaultLocation);

            return await LoadKubeConfigAsync(fileInfo, useRelativePaths).ConfigureAwait(false);
        }

        /// <summary>
        ///     Loads entire Kube Config from default or explicit file path
        /// </summary>
        /// <param name="kubeconfigPath">Explicit file path to kubeconfig. Set to null to use the default file path</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        public static K8SConfiguration LoadKubeConfig(string kubeconfigPath = null, bool useRelativePaths = true)
        {
            return LoadKubeConfigAsync(kubeconfigPath, useRelativePaths).GetAwaiter().GetResult();
        }

        /// <summary>
        ///     Loads Kube Config
        /// </summary>
        /// <param name="kubeconfig">Kube config file contents</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        public static async Task<K8SConfiguration> LoadKubeConfigAsync(
            FileInfo kubeconfig,
            bool useRelativePaths = true)
        {
            if (kubeconfig == null)
            {
                throw new ArgumentNullException(nameof(kubeconfig));
            }


            if (!kubeconfig.Exists)
            {
                throw new KubeConfigException($"kubeconfig file not found at {kubeconfig.FullName}");
            }

            using (var stream = kubeconfig.OpenRead())
            {
                var config = await KubeConfigYaml.LoadFromStreamAsync(stream).ConfigureAwait(false);

                if (useRelativePaths)
                {
                    config.FileName = kubeconfig.FullName;
                }

                return config;
            }
        }

        /// <summary>
        ///     Loads Kube Config
        /// </summary>
        /// <param name="kubeconfig">Kube config file contents</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        public static K8SConfiguration LoadKubeConfig(FileInfo kubeconfig, bool useRelativePaths = true)
        {
            return LoadKubeConfigAsync(kubeconfig, useRelativePaths).GetAwaiter().GetResult();
        }

        /// <summary>
        ///     Loads Kube Config
        /// </summary>
        /// <param name="kubeconfigStream">Kube config file contents stream</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        public static async Task<K8SConfiguration> LoadKubeConfigAsync(Stream kubeconfigStream)
        {
            return await KubeConfigYaml.LoadFromStreamAsync(kubeconfigStream).ConfigureAwait(false);
        }

        /// <summary>
        ///     Loads Kube Config
        /// </summary>
        /// <param name="kubeconfigStream">Kube config file contents stream</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        public static K8SConfiguration LoadKubeConfig(Stream kubeconfigStream)
        {
            return LoadKubeConfigAsync(kubeconfigStream).GetAwaiter().GetResult();
        }

        /// <summary>
        ///     Loads Kube Config
        /// </summary>
        /// <param name="kubeConfigs">List of kube config file contents</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        /// <remarks>
        ///     The kube config files will be merges into a single <see cref="K8SConfiguration"/>, where first occurrence wins.
        ///     See https://kubernetes.io/docs/concepts/configuration/organize-cluster-access-kubeconfig/#merging-kubeconfig-files.
        /// </remarks>
        internal static K8SConfiguration LoadKubeConfig(FileInfo[] kubeConfigs, bool useRelativePaths = true)
        {
            return LoadKubeConfigAsync(kubeConfigs, useRelativePaths).GetAwaiter().GetResult();
        }

        /// <summary>
        ///     Loads Kube Config
        /// </summary>
        /// <param name="kubeConfigs">List of kube config file contents</param>
        /// <param name="useRelativePaths">When <see langword="true"/>, the paths in the kubeconfig file will be considered to be relative to the directory in which the kubeconfig
        /// file is located. When <see langword="false"/>, the paths will be considered to be relative to the current working directory.</param>
        /// <returns>Instance of the <see cref="K8SConfiguration"/> class</returns>
        /// <remarks>
        ///     The kube config files will be merges into a single <see cref="K8SConfiguration"/>, where first occurrence wins.
        ///     See https://kubernetes.io/docs/concepts/configuration/organize-cluster-access-kubeconfig/#merging-kubeconfig-files.
        /// </remarks>
        internal static async Task<K8SConfiguration> LoadKubeConfigAsync(
            FileInfo[] kubeConfigs,
            bool useRelativePaths = true)
        {
            var basek8SConfig = await LoadKubeConfigAsync(kubeConfigs[0], useRelativePaths).ConfigureAwait(false);

            for (var i = 1; i < kubeConfigs.Length; i++)
            {
                var mergek8SConfig = await LoadKubeConfigAsync(kubeConfigs[i], useRelativePaths).ConfigureAwait(false);
                MergeKubeConfig(basek8SConfig, mergek8SConfig);
            }

            return basek8SConfig;
        }

        /// <summary>
        /// Tries to get the full path to a file referenced from the Kubernetes configuration.
        /// </summary>
        /// <param name="configuration">
        /// The Kubernetes configuration.
        /// </param>
        /// <param name="path">
        /// The path to resolve.
        /// </param>
        /// <returns>
        /// When possible a fully qualified path to the file.
        /// </returns>
        /// <remarks>
        /// For example, if the configuration file is at "C:\Users\me\kube.config" and path is "ca.crt",
        /// this will return "C:\Users\me\ca.crt". Similarly, if path is "D:\ca.cart", this will return
        /// "D:\ca.crt".
        /// </remarks>
        private static string GetFullPath(K8SConfiguration configuration, string path)
        {
            // If we don't have a file name,
            if (string.IsNullOrWhiteSpace(configuration.FileName) || Path.IsPathRooted(path))
            {
                return path;
            }
            else
            {
                return Path.Combine(Path.GetDirectoryName(configuration.FileName), path);
            }
        }

        /// <summary>
        /// Merges kube config files together, preferring configuration present in the base config over the merge config.
        /// </summary>
        /// <param name="basek8SConfig">The <see cref="K8SConfiguration"/> to merge into</param>
        /// <param name="mergek8SConfig">The <see cref="K8SConfiguration"/> to merge from</param>
        private static void MergeKubeConfig(K8SConfiguration basek8SConfig, K8SConfiguration mergek8SConfig)
        {
            // For scalar values, prefer local values
            basek8SConfig.CurrentContext = basek8SConfig.CurrentContext ?? mergek8SConfig.CurrentContext;
            basek8SConfig.FileName = basek8SConfig.FileName ?? mergek8SConfig.FileName;

            // Kinds must match in kube config, otherwise throw.
            if (basek8SConfig.Kind != mergek8SConfig.Kind)
            {
                throw new KubeConfigException(
                    $"kubeconfig \"kind\" are different between {basek8SConfig.FileName} and {mergek8SConfig.FileName}");
            }

            if (mergek8SConfig.Preferences != null)
            {
                foreach (var preference in mergek8SConfig.Preferences)
                {
                    if (basek8SConfig.Preferences?.ContainsKey(preference.Key) == false)
                    {
                        basek8SConfig.Preferences[preference.Key] = preference.Value;
                    }
                }
            }

            // Note, Clusters, Contexts, and Extensions are map-like in config despite being represented as a list here:
            // https://github.com/kubernetes/client-go/blob/ede92e0fe62deed512d9ceb8bf4186db9f3776ff/tools/clientcmd/api/types.go#L238
            basek8SConfig.Extensions = MergeLists(basek8SConfig.Extensions, mergek8SConfig.Extensions, (s) => s.Name);
#if K8S_AOT
            basek8SConfig.Clusters = MergeLists(basek8SConfig.Clusters, mergek8SConfig.Clusters, (s) => s.Name).ToList();
            basek8SConfig.Users = MergeLists(basek8SConfig.Users, mergek8SConfig.Users, (s) => s.Name).ToList();
            basek8SConfig.Contexts = MergeLists(basek8SConfig.Contexts, mergek8SConfig.Contexts, (s) => s.Name).ToList();
#else
            basek8SConfig.Clusters = MergeLists(basek8SConfig.Clusters, mergek8SConfig.Clusters, (s) => s.Name);
            basek8SConfig.Users = MergeLists(basek8SConfig.Users, mergek8SConfig.Users, (s) => s.Name);
            basek8SConfig.Contexts = MergeLists(basek8SConfig.Contexts, mergek8SConfig.Contexts, (s) => s.Name);
#endif
        }

        private static IEnumerable<T> MergeLists<T>(IEnumerable<T> baseList, IEnumerable<T> mergeList,
            Func<T, string> getNameFunc)
        {
            if (mergeList != null && mergeList.Any())
            {
                var mapping = new Dictionary<string, T>();
                foreach (var item in baseList)
                {
                    mapping[getNameFunc(item)] = item;
                }

                foreach (var item in mergeList)
                {
                    var name = getNameFunc(item);
                    if (!mapping.ContainsKey(name))
                    {
                        mapping[name] = item;
                    }
                }

                return mapping.Values;
            }

            return baseList;
        }
    }
}
