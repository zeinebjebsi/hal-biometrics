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

namespace HAL.Adapters.SupremaV2
{
    /// <summary>
    /// Adaptateur Suprema V2 avec intégration du SDK natif BS_SDK_V2.dll
    /// Gère la connexion/déconnexion réelle aux devices Suprema
    /// </summary>
    public class SupremaV2Adapter : IDeviceAdapter
    {
        private static bool _sdkInitialized = false;
        private static readonly object _sdkLock = new object();

        private DeviceIdentity _identity;
        private DeviceStatus _status = DeviceStatus.Disconnected;
        private int _deviceHandle = -1;
        private SupremaV2Native.BSDeviceInfo _deviceInfo;

        public DeviceIdentity Identity => _identity;

        public string VendorName => "Suprema";

        HAL.Kernel.Enums.DeviceStatus IDeviceAdapter.Status => (HAL.Kernel.Enums.DeviceStatus)(int)_status;

        public IntPtr Handle => new IntPtr(_deviceHandle);

        public IEnumerable<ICapability> Capabilities => Array.Empty<ICapability>();

        /// <summary>
        /// Constructeur - Initialise le SDK Suprema si nécessaire
        /// </summary>
        public SupremaV2Adapter()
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

                    // Timeout par défaut 5 secondes (5000 ms)
                    int timeout = 5000;
                    if (options?.ContainsKey("Timeout") == true)
                    {
                        if (int.TryParse(options["Timeout"]?.ToString(), out int timeoutValue))
                        {
                            timeout = timeoutValue * 1000; // Convertir en millisecondes
                        }
                    }

                    // Créer un handle de device
                    _deviceHandle = SupremaV2Native.BS_OpenDevice();
                    if (_deviceHandle < 0)
                    {
                        string errorMsg = SupremaV2Native.GetErrorDescription(_deviceHandle);
                        _status = DeviceStatus.Disconnected;
                        return OperationResult.Fail($"Failed to open device handle. Error: {errorMsg}");
                    }

                    // Connexion TCP
                    int result = SupremaV2Native.BS_ConnectTCP(_deviceHandle, ipAddress, port, timeout);
                    if (result != SupremaV2Native.BS_SUCCESS)
                    {
                        SupremaV2Native.BS_CloseDevice(_deviceHandle);
                        _deviceHandle = -1;
                        string errorMsg = SupremaV2Native.GetErrorDescription(result);
                        _status = DeviceStatus.Disconnected;
                        return OperationResult.Fail($"Failed to connect to Suprema device at {ipAddress}:{port}. Error: {errorMsg}");
                    }

                    // Authentification si mot de passe fourni
                    if (options?.ContainsKey("Password") == true)
                    {
                        string password = options["Password"]?.ToString();
                        if (!string.IsNullOrEmpty(password))
                        {
                            result = SupremaV2Native.BS_Auth(_deviceHandle, password);
                            if (result != SupremaV2Native.BS_SUCCESS)
                            {
                                System.Diagnostics.Debug.WriteLine($"Warning: Authentication failed: {SupremaV2Native.GetErrorDescription(result)}");
                            }
                        }
                    }

                    // Récupérer les infos du device
                    _deviceInfo = new SupremaV2Native.BSDeviceInfo();
                    result = SupremaV2Native.BS_GetDeviceInfo(_deviceHandle, ref _deviceInfo);
                    if (result != SupremaV2Native.BS_SUCCESS)
                    {
                        System.Diagnostics.Debug.WriteLine($"Warning: Could not get device info: {SupremaV2Native.GetErrorDescription(result)}");
                    }

                    _identity = identity;
                    _status = DeviceStatus.Connected;

                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    if (_deviceHandle >= 0)
                    {
                        SupremaV2Native.BS_CloseDevice(_deviceHandle);
                        _deviceHandle = -1;
                    }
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
                        // Déconnexion
                        int result = SupremaV2Native.BS_Disconnect(_deviceHandle);
                        if (result != SupremaV2Native.BS_SUCCESS)
                        {
                            string errorMsg = SupremaV2Native.GetErrorDescription(result);
                            System.Diagnostics.Debug.WriteLine($"Warning during disconnect: {errorMsg}");
                        }

                        // Fermer le handle
                        result = SupremaV2Native.BS_CloseDevice(_deviceHandle);
                        if (result != SupremaV2Native.BS_SUCCESS)
                        {
                            string errorMsg = SupremaV2Native.GetErrorDescription(result);
                            System.Diagnostics.Debug.WriteLine($"Warning during close device: {errorMsg}");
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

                    var info = new SupremaV2Native.BSDeviceInfo();
                    int result = SupremaV2Native.BS_GetDeviceInfo(_deviceHandle, ref info);

                    if (result != SupremaV2Native.BS_SUCCESS)
                    {
                        return OperationResult<DeviceInfo>.Fail($"Failed to get device info: {SupremaV2Native.GetErrorDescription(result)}");
                    }

                    var deviceInfo = new DeviceInfo
                    {
                        SerialNumber = info.macAddr ?? "Unknown",
                        Model = info.productName ?? "Suprema Device",
                        Manufacturer = "Suprema",
                        FirmwareVersion = info.firmwareVersion ?? "Unknown",
                        HardwareVersion = info.kernelVersion ?? "Unknown",
                        DeviceType = GetDeviceTypeName(info.deviceType),
                        MacAddress = info.macAddr,
                        Statistics = new Dictionary<string, object>(),
                        Properties = new Dictionary<string, object>
                        {
                            { "DeviceID", info.id },
                            { "Platform", info.platform },
                            { "BSVersion", info.bsVersion }
                        }
                    };

                    // Récupérer le nombre d'utilisateurs
                    int userCount = 0;
                    result = SupremaV2Native.BS_GetUserCount(_deviceHandle, ref userCount);
                    if (result == SupremaV2Native.BS_SUCCESS)
                    {
                        deviceInfo.Statistics["UserCount"] = userCount;
                    }

                    // Récupérer le nombre de logs
                    int logCount = 0;
                    result = SupremaV2Native.BS_GetLogCount(_deviceHandle, ref logCount);
                    if (result == SupremaV2Native.BS_SUCCESS)
                    {
                        deviceInfo.Statistics["LogCount"] = logCount;
                    }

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
            return Task.FromResult(OperationResult<T>.Fail($"Capability '{capabilityId}' is not implemented for Suprema."));
        }

        public Task<OperationResult> ExecuteAsync(string capabilityId, string operation, IDictionary<string, object> parameters = null, CancellationToken ct = default)
        {
            return Task.FromResult(OperationResult.Fail($"Capability '{capabilityId}' is not implemented for Suprema."));
        }

        public void Dispose()
        {
            if (_deviceHandle >= 0)
            {
                try
                {
                    SupremaV2Native.BS_Disconnect(_deviceHandle);
                    SupremaV2Native.BS_CloseDevice(_deviceHandle);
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
        /// Assure que le SDK Suprema est initialisé (thread-safe)
        /// </summary>
        private static void EnsureSdkInitialized()
        {
            if (!_sdkInitialized)
            {
                lock (_sdkLock)
                {
                    if (!_sdkInitialized)
                    {
                        int result = SupremaV2Native.BS_Init();
                        if (result != SupremaV2Native.BS_SUCCESS)
                        {
                            throw new InvalidOperationException($"Failed to initialize Suprema SDK: {SupremaV2Native.GetErrorDescription(result)}");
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
        /// Extrait le port depuis DeviceIdentity ou options (défaut: 51211)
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

            // Port par défaut Suprema
            return SupremaV2Native.BS_TCP_SERVER_PORT_DEFAULT;
        }

        /// <summary>
        /// Obtient le nom du type de device
        /// </summary>
        private string GetDeviceTypeName(uint deviceType)
        {
            switch (deviceType)
            {
                case SupremaV2Native.BS_DEVICE_BIOSTATION:
                    return "BioStation";
                case SupremaV2Native.BS_DEVICE_BIOSTATION2:
                    return "BioStation 2";
                case SupremaV2Native.BS_DEVICE_BIOLITE:
                    return "BioLite";
                case SupremaV2Native.BS_DEVICE_XSTATION:
                    return "X-Station";
                case SupremaV2Native.BS_DEVICE_BIOSTATION_T2:
                    return "BioStation T2";
                case SupremaV2Native.BS_DEVICE_FACESTATION:
                    return "FaceStation";
                case SupremaV2Native.BS_DEVICE_BIOSTATION_A2:
                    return "BioStation A2";
                case SupremaV2Native.BS_DEVICE_FACESTATION2:
                    return "FaceStation 2";
                default:
                    return $"Unknown ({deviceType})";
            }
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
