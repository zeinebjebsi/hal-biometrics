using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using HAL.Contracts;
using HAL.Kernel;
using HAL.Kernel.Capabilities;
using HAL.Kernel.Enums;
using HAL.Kernel.Models;
using HAL.Kernel.Results;

namespace HAL.Adapters.Anviz
{
    /// <summary>
    /// Adaptateur Anviz avec intégration du SDK natif tc-b_new_sdk.dll
    /// Gère la connexion/déconnexion réelle aux devices Anviz
    /// </summary>
    public class AnvizAdapter : IDeviceAdapter
    {
        private static bool _sdkInitialized = false;
        private static readonly object _sdkLock = new object();

        private DeviceIdentity _identity;
        private DeviceStatus _status = DeviceStatus.Disconnected;
        private int _deviceHandle = -1;
        private AnvizNative.DEVICE_INFO _deviceInfo;

        public DeviceIdentity Identity => _identity;

        public string VendorName => "Anviz";

        HAL.Kernel.Enums.DeviceStatus IDeviceAdapter.Status => (HAL.Kernel.Enums.DeviceStatus)(int)_status;

        public IntPtr Handle => new IntPtr(_deviceHandle);

        public IEnumerable<ICapability> Capabilities => Array.Empty<ICapability>();

        /// <summary>
        /// Constructeur - Initialise le SDK Anviz si nécessaire
        /// </summary>
        public AnvizAdapter()
        {
            EnsureSdkInitialized();
        }

        public Task<OperationResult> ConnectAsync(DeviceIdentity identity, IDictionary<string, object> options = null, CancellationToken ct = default)
        {
            if (identity == null) throw new ArgumentNullException(nameof(identity));

            return Task.Run(() =>
            {
                try
                {
                    // Extraire l'IP et le port depuis l'identité
                    string ipAddress = ExtractIpAddress(identity);
                    int port = ExtractPort(identity, options);

                    // Timeout par défaut 5 secondes
                    int timeout = 5;
                    if (options?.ContainsKey("Timeout") == true)
                    {
                        if (int.TryParse(options["Timeout"]?.ToString(), out int timeoutValue))
                        {
                            timeout = timeoutValue;
                        }
                    }

                    // Connexion au device via le SDK
                    _deviceHandle = AnvizNative.CKT_ConnectTCP(ipAddress, port, timeout);

                    if (_deviceHandle < 0)
                    {
                        string errorMsg = AnvizNative.GetErrorDescription(_deviceHandle);
                        _status = DeviceStatus.Disconnected;
                        return OperationResult.Fail($"Failed to connect to Anviz device at {ipAddress}:{port}. Error: {errorMsg}");
                    }

                    // Récupérer les infos du device
                    _deviceInfo = new AnvizNative.DEVICE_INFO();
                    int result = AnvizNative.CKT_GetDeviceInfo(_deviceHandle, ref _deviceInfo);
                    if (result != AnvizNative.CKT_SUCCESS)
                    {
                        System.Diagnostics.Debug.WriteLine($"Warning: Could not get device info: {AnvizNative.GetErrorDescription(result)}");
                    }

                    _identity = identity;
                    _status = DeviceStatus.Connected;

                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _status = DeviceStatus.Disconnected;
                    return OperationResult.Fail($"Connection error: {ex.Message}");
                }
            }, ct);
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options = null, CancellationToken ct = default)
        {
            var identity = DeviceIdentity.CreateTcp(VendorName, ipAddress, port);
            return ConnectAsync(identity, options, ct);
        }

        public Task<OperationResult> DisconnectAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    if (_deviceHandle >= 0)
                    {
                        int result = AnvizNative.CKT_Disconnect(_deviceHandle);
                        if (result != AnvizNative.CKT_SUCCESS)
                        {
                            string errorMsg = AnvizNative.GetErrorDescription(result);
                            System.Diagnostics.Debug.WriteLine($"Warning during disconnect: {errorMsg}");
                        }
                        _deviceHandle = -1;
                    }

                    _status = DeviceStatus.Disconnected;
                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _status = DeviceStatus.Disconnected;
                    return OperationResult.Fail($"Disconnection error: {ex.Message}");
                }
            }, ct);
        }

        public Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    if (_deviceHandle < 0)
                    {
                        return OperationResult<DeviceInfo>.Fail("Device not connected");
                    }

                    var info = new AnvizNative.DEVICE_INFO();
                    int result = AnvizNative.CKT_GetDeviceInfo(_deviceHandle, ref info);

                    if (result != AnvizNative.CKT_SUCCESS)
                    {
                        return OperationResult<DeviceInfo>.Fail($"Failed to get device info: {AnvizNative.GetErrorDescription(result)}");
                    }

                    var deviceInfo = new DeviceInfo
                    {
                        SerialNumber = info.SerialNumber ?? "Unknown",
                        Model = "Anviz TC-B",
                        Manufacturer = "Anviz",
                        FirmwareVersion = info.FirmwareVersion ?? "Unknown",
                        Statistics = new Dictionary<string, object>
                        {
                            { "UserCount", (int)info.UserCount },
                            { "LogCount", (int)info.LogCount },
                            { "FPCount", (int)info.FPCount },
                            { "CardCount", (int)info.CardCount },
                            { "FaceCount", (int)info.FaceCount }
                        }
                    };

                    return OperationResult<DeviceInfo>.Ok(deviceInfo);
                }
                catch (Exception ex)
                {
                    return OperationResult<DeviceInfo>.Fail($"Error getting device info: {ex.Message}");
                }
            }, ct);
        }

        public bool HasCapability(string capabilityId) => false;

        public ICapability GetCapability(string capabilityId) => null;

        public Task<OperationResult<T>> ExecuteAsync<T>(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<T>.Fail($"Capability '{capabilityId}' is not implemented for Anviz."));
        }

        public Task<OperationResult> ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail($"Capability '{capabilityId}' is not implemented for Anviz."));
        }

        public void Dispose()
        {
            if (_deviceHandle >= 0)
            {
                try
                {
                    AnvizNative.CKT_Disconnect(_deviceHandle);
                    _deviceHandle = -1;
                }
                catch
                {
                    // Ignore errors during dispose
                }
            }
        }

        #region Méthodes privées

        /// <summary>
        /// Assure que le SDK Anviz est initialisé (thread-safe)
        /// </summary>
        private static void EnsureSdkInitialized()
        {
            if (!_sdkInitialized)
            {
                lock (_sdkLock)
                {
                    if (!_sdkInitialized)
                    {
                        int result = AnvizNative.CKT_Init();
                        if (result != AnvizNative.CKT_SUCCESS)
                        {
                            throw new InvalidOperationException($"Failed to initialize Anviz SDK: {AnvizNative.GetErrorDescription(result)}");
                        }
                        _sdkInitialized = true;
                    }
                }
            }
        }

        /// <summary>
        /// Extrait l'adresse IP depuis DeviceIdentity
        /// </summary>
        private string ExtractIpAddress(DeviceIdentity identity)
        {
            // Priorité à la propriété IpAddress si disponible
            if (!string.IsNullOrEmpty(identity.IpAddress))
            {
                return identity.IpAddress;
            }

            // Sinon, parser le ConnectionUri
            if (!string.IsNullOrEmpty(identity.ConnectionUri))
            {
                if (identity.ConnectionUri.StartsWith("http://") || identity.ConnectionUri.StartsWith("https://"))
                {
                    var uri = new Uri(identity.ConnectionUri);
                    return uri.Host;
                }
                
                // Format: IP:PORT ou juste IP
                var parts = identity.ConnectionUri.Split(':');
                return parts[0];
            }

            throw new InvalidOperationException("Cannot extract IP address from DeviceIdentity");
        }

        /// <summary>
        /// Extrait le port depuis DeviceIdentity ou options (défaut: 5010)
        /// </summary>
        private int ExtractPort(DeviceIdentity identity, IDictionary<string, object> options)
        {
            // Essayer depuis les options
            if (options?.ContainsKey("Port") == true)
            {
                if (int.TryParse(options["Port"]?.ToString(), out int optionPort))
                {
                    return optionPort;
                }
            }

            // Essayer depuis la propriété Port
            if (identity.Port > 0)
            {
                return identity.Port;
            }

            // Essayer depuis l'URI
            if (!string.IsNullOrEmpty(identity.ConnectionUri))
            {
                if (identity.ConnectionUri.StartsWith("http://") || identity.ConnectionUri.StartsWith("https://"))
                {
                    var uri = new Uri(identity.ConnectionUri);
                    if (uri.Port > 0)
                    {
                        return uri.Port;
                    }
                }

                // Essayer depuis le format IP:PORT
                var parts = identity.ConnectionUri.Split(':');
                if (parts.Length > 1 && int.TryParse(parts[1].TrimEnd('/'), out int port))
                {
                    return port;
                }
            }

            // Port par défaut Anviz
            return 5010;
        }

        #endregion

        #region IDeviceAdapter Connection Validation

        public Task<OperationResult<bool>> IsConnectionValidAsync(CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult<bool>.Ok(_status == DeviceStatus.Connected));
        }

        public Task<OperationResult> EnsureConnectedOrReconnectAsync(CancellationToken ct = default)
        {
            if (_status == DeviceStatus.Connected)
            {
                return Task.FromResult(OperationResult.Ok());
            }
            return Task.FromResult(OperationResult.Fail("Device is not connected. Please reconnect."));
        }

        #endregion
    }
}
