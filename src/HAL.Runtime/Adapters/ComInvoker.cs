using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using HAL.Configuration.Models;
using HAL.Core.Models;
using HAL.Core.Results;
using HAL.Runtime.Execution;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Adapters
{
    /// <summary>
    /// TRUE Configuration-driven COM invoker that reads ALL method mappings from JSON
    /// and dynamically invokes COM object methods. NO hardcoded SDK method names.
    /// </summary>
    public class ComInvoker : IDisposable
    {
        private readonly SdkDefinition _config;
        private readonly ILogger _logger;
        private readonly int _machineNumber;
        private dynamic _comObject;
        private GenericMethodExecutor _methodExecutorInstance;
        private IteratorExecutor _iteratorExecutorInstance;
        private ConfigDrivenExecutor _configExecutorInstance;
        private bool _disposed;

        public bool IsConnected => _comObject != null;
        public SdkDefinition Configuration => _config;

        // Lazy initialization of executors
        private GenericMethodExecutor _methodExecutor
        {
            get
            {
                if (_methodExecutorInstance == null && _comObject != null)
                {
                    _methodExecutorInstance = new GenericMethodExecutor(_comObject, _logger);
                }
                return _methodExecutorInstance;
            }
        }

        private IteratorExecutor _iteratorExecutor
        {
            get
            {
                if (_iteratorExecutorInstance == null && _comObject != null)
                {
                    _iteratorExecutorInstance = new IteratorExecutor(_comObject, _logger);
                }
                return _iteratorExecutorInstance;
            }
        }

        /// <summary>
        /// Configuration-driven executor for vendor-agnostic method invocation.
        /// </summary>
        private ConfigDrivenExecutor _configExecutor
        {
            get
            {
                if (_configExecutorInstance == null && _comObject != null)
                {
                    _configExecutorInstance = new ConfigDrivenExecutor(_comObject, _machineNumber, _logger);
                }
                return _configExecutorInstance;
            }
        }

        public ComInvoker(SdkDefinition config, ILogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _machineNumber = config.Sdk?.MachineNumber ?? 1;
        }

        public OperationResult Initialize()
        {
            try
            {
                var progId = _config.Sdk?.ProgId;
                if (string.IsNullOrEmpty(progId))
                {
                    return OperationResult.Fail("COM ProgId not specified in configuration");
                }

                var comType = Type.GetTypeFromProgID(progId);
                if (comType == null)
                {
                    return OperationResult.Fail($"COM object '{progId}' not registered. Please register the DLL using regsvr32.");
                }

                _comObject = Activator.CreateInstance(comType);
                // Note: Executors are created lazily when needed to avoid potential
                // issues with passing the COM object to other classes during initialization
                return OperationResult.Ok();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to initialize COM object");
                return OperationResult.Fail(ex);
            }
        }

        #region Connection

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options = null)
        {
            return Task.Run(() =>
            {
                try
                {
                    if (_comObject == null)
                    {
                        var initResult = Initialize();
                        if (!initResult.Success)
                            return initResult;
                    }

                    // Execute pre-connect methods based on config and provided options
                    ExecutePreConnectMethods(options);

                    // Get connect method from config
                    var connectMethod = GetConnectionMethod("connect");
                    if (connectMethod == null)
                    {
                        return OperationResult.Fail("Connect method not configured");
                    }

                    // Build parameters - start with ip/port, then merge options
                    var parameters = new Dictionary<string, object>
                    {
                        { "ipAddress", ipAddress },
                        { "port", port }
                    };

                    if (options != null)
                    {
                        foreach (var opt in options)
                        {
                            parameters[opt.Key] = opt.Value;
                        }
                    }

                    var result = ExecuteMethod(connectMethod, parameters);

                    if (result is bool boolResult && boolResult)
                        return OperationResult.Ok();

                    return GetLastError("Connection failed");
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Connection failed");
                    return OperationResult.Fail(ex);
                }
            });
        }

        private void ExecutePreConnectMethods(IDictionary<string, object> options)
        {
            if (options == null || _config.Connection?.Methods == null)
                return;

            // Look for methods that should be called before connect (like setPassword)
            foreach (var methodKvp in _config.Connection.Methods)
            {
                if (methodKvp.Key == "connect" || methodKvp.Key == "disconnect" || methodKvp.Key == "getInfo")
                    continue;

                var method = methodKvp.Value;
                if (method?.Parameters == null)
                    continue;

                // Check if all required parameters for this method are provided in options
                var methodParams = new Dictionary<string, object>();
                bool hasAllParams = true;

                foreach (var param in method.Parameters)
                {
                    if (options.TryGetValue(param.Name, out var value))
                    {
                        methodParams[param.Name] = value;
                    }
                    else if (param.Default != null)
                    {
                        methodParams[param.Name] = param.Default;
                    }
                    else if (param.FixedValue != null)
                    {
                        methodParams[param.Name] = param.FixedValue;
                    }
                    else
                    {
                        hasAllParams = false;
                        break;
                    }
                }

                if (hasAllParams && methodParams.Count > 0)
                {
                    _logger?.LogDebug("Executing pre-connect method: {Method}", methodKvp.Key);
                    ExecuteMethod(method, methodParams);
                }
            }
        }

        public Task<OperationResult> DisconnectAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var disconnectMethod = GetConnectionMethod("disconnect");
                    if (disconnectMethod != null && _comObject != null)
                    {
                        ExecuteMethod(disconnectMethod, null);
                    }
                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            });
        }

        #endregion

        #region Device Info

        public Task<OperationResult<DeviceInfo>> GetDeviceInfoAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var info = new DeviceInfo
                    {
                        Manufacturer = _config.Sdk?.Name ?? "Unknown"
                    };

                    // Get info method from config (uses "multiple" pattern)
                    var getInfoMethod = GetConnectionMethod("getInfo");
                    if (getInfoMethod?.Multiple != null)
                    {
                        foreach (var subMethod in getInfoMethod.Multiple)
                        {
                            try
                            {
                                var args = BuildArgumentsForMethod(subMethod.ComMethod, subMethod.Parameters, null);
                                var paramIndexMap = BuildParamIndexMap(subMethod.Parameters);

                                var result = InvokeComMethod(subMethod.ComMethod, args, subMethod.Parameters);
                                if (result is bool boolResult && boolResult)
                                {
                                    // Extract value from the specified parameter
                                    if (subMethod.Mapping != null && paramIndexMap.TryGetValue(subMethod.Mapping.FromParam, out var idx))
                                    {
                                        var value = args[idx];
                                        if (value is StringBuilder sb)
                                            value = sb.ToString();

                                        SetDeviceInfoProperty(info, subMethod.Mapping.Property, value?.ToString());
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger?.LogDebug($"Failed to get {subMethod.ComMethod}: {ex.Message}");
                            }
                        }
                    }

                    return OperationResult<DeviceInfo>.Ok(info);
                }
                catch (Exception ex)
                {
                    return OperationResult<DeviceInfo>.Fail(ex);
                }
            });
        }

        #endregion

        #region Users

        public Task<OperationResult<int>> GetUserCountAsync()
        {
            return ExecuteCountMethodAsync("users", "count");
        }

        public Task<OperationResult<IEnumerable<Person>>> GetUsersAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    // Get the method configuration from JSON - NO HARDCODED METHOD NAMES
                    var method = GetOperationMethod("users", "getAll");
                    if (method == null)
                    {
                        return OperationResult<IEnumerable<Person>>.Fail("GetAll users method not configured");
                    }

                    // Use the config-driven executor to iterate through users
                    var result = _configExecutor.ExecuteIterator<Person>(method, null);

                    if (result.Success)
                    {
                        return OperationResult<IEnumerable<Person>>.Ok(result.Data);
                    }

                    return OperationResult<IEnumerable<Person>>.Fail(result.ErrorMessage);
                }
                catch (Exception ex)
                {
                    return OperationResult<IEnumerable<Person>>.Fail(ex);
                }
            });
        }

        public Task<OperationResult> AddUserAsync(Person person)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("users", "add");
                if (method == null)
                    return OperationResult.Fail("Add user method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", person.Id },
                    { "name", person.Name ?? "" },
                    { "password", "" },
                    { "privilege", (int)person.Privilege },
                    { "enabled", person.Enabled }
                };

                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult> DeleteUserAsync(string userId)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("users", "delete");
                if (method == null)
                    return OperationResult.Fail("Delete user method not configured");

                var inputParams = new Dictionary<string, object> { { "userId", userId } };
                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult<Person>> GetUserAsync(string userId)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("users", "get");
                if (method == null)
                    return OperationResult<Person>.Fail("Get user method not configured");

                return ExecuteWithMapping<Person>(method, new Dictionary<string, object> { { "userId", userId } });
            });
        }

        #endregion

        #region Attendance Logs

        public Task<OperationResult<int>> GetLogCountAsync()
        {
            return ExecuteCountMethodAsync("attendance", "count");
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetLogsAsync(DateTime? from = null, DateTime? to = null)
        {
            return Task.Run(() =>
            {
                try
                {
                    // Get the method configuration from JSON - NO HARDCODED METHOD NAMES
                    var method = GetOperationMethod("attendance", "getAll");
                    if (method == null)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail("GetAll attendance method not configured");
                    }

                    // Use the config-driven executor to iterate through logs
                    var result = _configExecutor.ExecuteIterator<AttendanceLog>(method, null);

                    if (result.Success)
                    {
                        // Apply date filters if provided
                        IEnumerable<AttendanceLog> filteredLogs = result.Data;
                        if (from.HasValue)
                        {
                            filteredLogs = filteredLogs.Where(l => l.Timestamp >= from.Value);
                        }
                        if (to.HasValue)
                        {
                            filteredLogs = filteredLogs.Where(l => l.Timestamp <= to.Value);
                        }
                        return OperationResult<IEnumerable<AttendanceLog>>.Ok(filteredLogs.ToList());
                    }

                    return OperationResult<IEnumerable<AttendanceLog>>.Fail(result.ErrorMessage);
                }
                catch (Exception ex)
                {
                    return OperationResult<IEnumerable<AttendanceLog>>.Fail(ex);
                }
            });
        }

        public Task<OperationResult<IEnumerable<AttendanceLog>>> GetNewLogsAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    // Get the method configuration from JSON - NO HARDCODED METHOD NAMES
                    var method = GetOperationMethod("attendance", "getNew");
                    if (method == null)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Fail("GetNew attendance method not configured");
                    }

                    // Use the config-driven executor to iterate through new logs
                    var result = _configExecutor.ExecuteIterator<AttendanceLog>(method, null);

                    if (result.Success)
                    {
                        return OperationResult<IEnumerable<AttendanceLog>>.Ok(result.Data);
                    }

                    return OperationResult<IEnumerable<AttendanceLog>>.Fail(result.ErrorMessage);
                }
                catch (Exception ex)
                {
                    return OperationResult<IEnumerable<AttendanceLog>>.Fail(ex);
                }
            });
        }

        public Task<OperationResult> ClearLogsAsync()
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("attendance", "clearLogs");
                if (method == null)
                    return OperationResult.Fail("ClearLogs method not configured");

                return ExecuteWithDeviceControl(method, null);
            });
        }

        #endregion

        #region Statistics

        public Task<OperationResult<int>> GetFingerprintCountAsync()
        {
            return ExecuteCountMethodAsync("statistics", "fingerprintCount");
        }

        public Task<OperationResult<int>> GetFaceCountAsync()
        {
            return ExecuteCountMethodAsync("statistics", "faceCount");
        }

        #endregion

        #region Biometrics

        public Task<OperationResult<byte[]>> GetFingerprintTemplateAsync(string userId, int fingerIndex)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("biometrics", "getFingerprintTemplate");
                if (method == null)
                    return OperationResult<byte[]>.Fail("GetFingerprintTemplate method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "fingerIndex", fingerIndex }
                };

                return ExecuteWithReturnValue<byte[]>(method, inputParams);
            });
        }

        public Task<OperationResult> SetFingerprintTemplateAsync(string userId, int fingerIndex, byte[] template)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("biometrics", "setFingerprintTemplate");
                if (method == null)
                    return OperationResult.Fail("SetFingerprintTemplate method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "fingerIndex", fingerIndex },
                    { "template", Convert.ToBase64String(template) }
                };

                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult<byte[]>> GetFaceTemplateAsync(string userId)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("biometrics", "getFaceTemplate");
                if (method == null)
                    return OperationResult<byte[]>.Fail("GetFaceTemplate method not configured");

                var inputParams = new Dictionary<string, object> { { "userId", userId } };
                return ExecuteWithReturnValue<byte[]>(method, inputParams);
            });
        }

        public Task<OperationResult> SetFaceTemplateAsync(string userId, byte[] template)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("biometrics", "setFaceTemplate");
                if (method == null)
                    return OperationResult.Fail("SetFaceTemplate method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "template", Convert.ToBase64String(template) },
                    { "length", template.Length }
                };

                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult> DeleteFingerprintAsync(string userId, int fingerIndex)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("biometrics", "deleteFingerprint");
                if (method == null)
                    return OperationResult.Fail("DeleteFingerprint method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "fingerIndex", fingerIndex }
                };

                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult> DeleteAllFingerprintsAsync(string userId)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("biometrics", "deleteAllFingerprints");
                if (method == null)
                {
                    // Fallback: try to delete individual fingerprints using deleteFingerprint method
                    var singleDeleteMethod = GetOperationMethod("biometrics", "deleteFingerprint");
                    if (singleDeleteMethod != null)
                    {
                        EnableDevice(false);
                        try
                        {
                            for (int i = 0; i < 10; i++)
                            {
                                try
                                {
                                    var inputParams = new Dictionary<string, object>
                                    {
                                        { "userId", userId },
                                        { "fingerIndex", i }
                                    };
                                    _configExecutor.Execute(singleDeleteMethod, inputParams);
                                }
                                catch { }
                            }
                            return OperationResult.Ok();
                        }
                        finally
                        {
                            EnableDevice(true);
                        }
                    }
                    return OperationResult.Fail("DeleteAllFingerprints method not configured");
                }

                var allParams = new Dictionary<string, object> { { "userId", userId } };
                return ExecuteWithDeviceControl(method, allParams);
            });
        }

        public Task<OperationResult> DeleteFaceAsync(string userId)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("biometrics", "deleteFace");
                if (method == null)
                    return OperationResult.Fail("DeleteFace method not configured");

                var inputParams = new Dictionary<string, object> { { "userId", userId } };
                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult> StartFingerprintEnrollAsync(string userId, int fingerIndex)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("biometrics", "startFingerprintEnroll");
                if (method == null)
                    return OperationResult.Fail("StartFingerprintEnroll method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "fingerIndex", fingerIndex }
                };

                return _configExecutor.Execute(method, inputParams);
            });
        }

        public Task<OperationResult> StartFaceEnrollAsync(string userId)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("biometrics", "startFaceEnroll");
                if (method == null)
                    return OperationResult.Fail("StartFaceEnroll method not configured");

                var inputParams = new Dictionary<string, object> { { "userId", userId } };
                return _configExecutor.Execute(method, inputParams);
            });
        }

        public Task<OperationResult> CancelEnrollmentAsync()
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("biometrics", "cancelEnrollment");
                if (method == null)
                    return OperationResult.Fail("CancelEnrollment method not configured");

                return _configExecutor.Execute(method, null);
            });
        }

        #endregion

        #region Cards

        public Task<OperationResult<string>> GetCardNumberAsync(string userId)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("cards", "getCardNumber");
                if (method == null)
                    return OperationResult<string>.Fail("GetCardNumber method not configured");

                var inputParams = new Dictionary<string, object> { { "userId", userId } };
                return ExecuteWithReturnValue<string>(method, inputParams);
            });
        }

        public Task<OperationResult> SetCardNumberAsync(string userId, string cardNumber)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("cards", "setCardNumber");
                if (method == null)
                    return OperationResult.Fail("SetCardNumber method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "userId", userId },
                    { "cardNumber", cardNumber }
                };

                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult> DeleteCardAsync(string userId)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("cards", "deleteCard");
                if (method == null)
                    return OperationResult.Fail("DeleteCard method not configured");

                var inputParams = new Dictionary<string, object> { { "userId", userId } };
                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        #endregion

        #region Capture

        public Task<OperationResult<byte[]>> CaptureImageAsync()
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("capture", "captureImage");
                if (method == null)
                    return OperationResult<byte[]>.Fail("CaptureImage method not configured");

                return ExecuteWithReturnValue<byte[]>(method, null);
            });
        }

        #endregion

        #region Clear Data

        public Task<OperationResult> ClearAllDataAsync()
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("device", "clearAllData");
                if (method == null)
                    return OperationResult.Fail("ClearAllData method not configured");

                return ExecuteWithDeviceControl(method, null);
            });
        }

        public Task<OperationResult<string>> GetSdkVersionAsync()
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("device", "getSdkVersion");
                if (method == null)
                    return OperationResult<string>.Fail("GetSdkVersion method not configured");

                return ExecuteWithReturnValue<string>(method, null);
            });
        }

        #endregion

        #region Doors

        public Task<OperationResult> OpenDoorAsync(int doorId = 1, int delaySeconds = 5)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("doors", "open");
                if (method == null)
                    return OperationResult.Fail("OpenDoor method not configured");

                var inputParams = new Dictionary<string, object> { { "delay", delaySeconds } };
                return _methodExecutor.Execute(method, inputParams);
            });
        }

        #endregion

        #region Device Operations

        public Task<OperationResult> SyncTimeAsync()
        {
            return ExecuteDeviceMethodAsync("syncTime");
        }

        public Task<OperationResult<DateTime>> GetDeviceTimeAsync()
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "getTime");
                if (method == null)
                    return OperationResult<DateTime>.Fail("GetTime method not configured");

                return ExecuteWithReturnValue<DateTime>(method, null);
            });
        }

        public Task<OperationResult> SetDeviceTimeAsync(DateTime time)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "setTime");
                if (method == null)
                    return OperationResult.Fail("SetTime method not configured");

                var inputParams = new Dictionary<string, object>
                {
                    { "year", time.Year },
                    { "month", time.Month },
                    { "day", time.Day },
                    { "hour", time.Hour },
                    { "minute", time.Minute },
                    { "second", time.Second }
                };

                return _methodExecutor.Execute(method, inputParams);
            });
        }

        public Task<OperationResult<string>> GetDeviceIpAsync()
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "getDeviceIP");
                if (method == null)
                    return OperationResult<string>.Fail("GetDeviceIP method not configured");

                return ExecuteWithReturnValue<string>(method, null);
            });
        }

        public Task<OperationResult> SetDeviceIpAsync(string ipAddress)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("device", "setDeviceIP");
                if (method == null)
                    return OperationResult.Fail("SetDeviceIP method not configured");

                var inputParams = new Dictionary<string, object> { { "ipAddress", ipAddress } };
                return ExecuteWithDeviceControl(method, inputParams);
            });
        }

        public Task<OperationResult> SetCommPasswordAsync(string password)
        {
            return Task.Run(() =>
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("device", "setCommPassword");
                if (method == null)
                    return OperationResult.Fail("SetCommPassword method not configured");

                var inputParams = new Dictionary<string, object> { { "password", password } };
                return _configExecutor.Execute(method, inputParams);
            });
        }

        public Task<OperationResult> EnableDeviceAsync(bool enable)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "enableDevice");
                if (method == null)
                    return OperationResult.Fail("EnableDevice method not configured");

                var inputParams = new Dictionary<string, object> { { "enabled", enable } };
                return _methodExecutor.Execute(method, inputParams);
            });
        }

        public Task<OperationResult> RefreshDataAsync()
        {
            return ExecuteDeviceMethodAsync("refreshData");
        }

        public Task<OperationResult<string>> GetPlatformAsync()
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "getPlatform");
                if (method == null)
                    return OperationResult<string>.Fail("GetPlatform method not configured");

                return ExecuteWithReturnValue<string>(method, null);
            });
        }

        public Task<OperationResult<string>> GetVendorAsync()
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "getVendor");
                if (method == null)
                    return OperationResult<string>.Fail("GetVendor method not configured");

                return ExecuteWithReturnValue<string>(method, null);
            });
        }

        public Task<OperationResult<string>> GetVendorNameAsync()
        {
            return GetVendorAsync();
        }

        public Task<OperationResult> RebootAsync()
        {
            return ExecuteDeviceMethodAsync("reboot");
        }

        public Task<OperationResult> PowerOffAsync()
        {
            return ExecuteDeviceMethodAsync("powerOff");
        }

        public Task<OperationResult<int>> GetLastErrorCodeAsync()
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", "getLastError");
                if (method == null)
                    return OperationResult<int>.Fail("GetLastError method not configured");

                return ExecuteWithReturnValue<int>(method, null);
            });
        }

        #endregion

        #region Real-time Events

        public Task<OperationResult> StartRealTimeEventsAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    var eventMask = _config.Events?.RealTime?.EventMask ?? 65535;
                    var enableMethod = _config.Events?.RealTime?.EnableMethod;

                    if (string.IsNullOrEmpty(enableMethod))
                        return OperationResult.Fail("RealTime enable method not configured");

                    var result = InvokeComMethod(enableMethod, new object[] { _machineNumber, eventMask });
                    return result is bool boolResult && boolResult
                        ? OperationResult.Ok()
                        : OperationResult.Fail("Failed to start events");
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(ex);
                }
            });
        }

        public Task<OperationResult> StopRealTimeEventsAsync()
        {
            return Task.FromResult(OperationResult.Ok());
        }

        #endregion

        #region Generic Execution Methods

        /// <summary>
        /// Execute any method from configuration by section and operation name.
        /// This is the core of the TRUE HAL - completely config-driven.
        /// </summary>
        public Task<OperationResult<T>> ExecuteAsync<T>(string section, string operation, Dictionary<string, object> inputParams = null)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod(section, operation);
                if (method == null)
                    return OperationResult<T>.Fail($"Method '{operation}' not found in section '{section}'");

                // Check if this is an iterator method
                if (method.Iterator != null)
                {
                    // For iterator methods, we can't return a single value
                    return OperationResult<T>.Fail("Use ExecuteIteratorAsync for iterator methods");
                }

                return _methodExecutor.Execute<T>(method, inputParams);
            });
        }

        /// <summary>
        /// Execute an iterator method from configuration.
        /// </summary>
        public Task<OperationResult<IEnumerable<T>>> ExecuteIteratorAsync<T>(
            string section,
            string operation,
            Func<Dictionary<string, object>, T> mapResult,
            Dictionary<string, object> inputParams = null) where T : class
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod(section, operation);
                if (method == null)
                    return OperationResult<IEnumerable<T>>.Fail($"Method '{operation}' not found in section '{section}'");

                return _iteratorExecutor.ExecuteIterator<T>(method, mapResult, inputParams);
            });
        }

        #endregion

        #region Private Helpers

        private MethodMapping GetConnectionMethod(string name)
        {
            if (_config.Connection?.Methods == null)
                return null;

            _config.Connection.Methods.TryGetValue(name, out var method);
            return method;
        }

        private MethodMapping GetOperationMethod(string section, string operation)
        {
            OperationSection opSection = null;

            // First, check if this is a capability ID (contains '.')
            if (section.Contains("."))
            {
                // Try to resolve from capability config
                var capConfig = _config.GetCapability(section);
                if (capConfig?.Operations != null && capConfig.Operations.TryGetValue(operation, out var capMethod))
                {
                    return capMethod;
                }
                // Fall through to try legacy mapping
            }

            switch (section.ToLowerInvariant())
            {
                case "users":
                    opSection = _config.Users;
                    break;
                case "attendance":
                    opSection = _config.Attendance;
                    break;
                case "accesscontrol":
                    opSection = _config.AccessControl;
                    break;
                case "doors":
                    opSection = _config.Doors;
                    break;
                case "biometrics":
                    opSection = _config.Biometrics;
                    break;
                case "cards":
                    opSection = _config.Cards ?? GetSectionByName("Cards");
                    break;
                case "capture":
                    opSection = GetSectionByName("Capture");
                    break;
                case "statistics":
                    opSection = _config.Statistics ?? GetStatisticsSection();
                    break;
                case "device":
                    opSection = _config.Device ?? GetDeviceSection();
                    break;
                case "alarms":
                    opSection = _config.Alarms;
                    break;
            }

            if (opSection?.Methods == null)
                return null;

            opSection.Methods.TryGetValue(operation, out var method);
            return method;
        }

        private OperationSection GetSectionByName(string sectionName)
        {
            var prop = _config.GetType().GetProperty(sectionName);
            return prop?.GetValue(_config) as OperationSection;
        }

        private OperationSection GetStatisticsSection()
        {
            return GetSectionByName("Statistics");
        }

        private OperationSection GetDeviceSection()
        {
            return GetSectionByName("Device");
        }

        private Task<OperationResult<int>> ExecuteCountMethodAsync(string section, string operation)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod(section, operation);
                if (method == null)
                    return OperationResult<int>.Fail($"{operation} method not configured in {section}");

                return ExecuteWithReturnValue<int>(method, null);
            });
        }

        private Task<OperationResult> ExecuteDeviceMethodAsync(string operation)
        {
            return Task.Run(() =>
            {
                var method = GetOperationMethod("device", operation);
                if (method == null)
                    return OperationResult.Fail($"{operation} method not configured");

                return _methodExecutor.Execute(method, null);
            });
        }

        private OperationResult ExecuteWithDeviceControl(MethodMapping method, Dictionary<string, object> inputParams)
        {
            try
            {
                // Disable device before operation
                EnableDevice(false);

                try
                {
                    return _methodExecutor.Execute(method, inputParams);
                }
                finally
                {
                    // Re-enable device
                    EnableDevice(true);
                }
            }
            catch (Exception ex)
            {
                try { EnableDevice(true); } catch { }
                return OperationResult.Fail(ex);
            }
        }

        private OperationResult<T> ExecuteWithReturnValue<T>(MethodMapping method, Dictionary<string, object> inputParams)
        {
            try
            {
                var args = BuildArgumentsForMethod(method.ComMethod, method.Parameters, inputParams);
                var paramIndexMap = BuildParamIndexMap(method.Parameters);

                var result = InvokeComMethod(method.ComMethod ?? method.NativeFunction, args, method.Parameters);

                // Check if method returned false (failure)
                if (result is bool boolResult && !boolResult)
                {
                    return OperationResult<T>.Fail("Method returned false");
                }

                // Extract return value from parameters if specified
                if (method.Returns != null)
                {
                    object value = null;

                    if (!string.IsNullOrEmpty(method.Returns.FromParam))
                    {
                        if (paramIndexMap.TryGetValue(method.Returns.FromParam, out var idx))
                        {
                            value = args[idx];
                            if (value is StringBuilder sb)
                                value = sb.ToString();
                        }
                    }
                    else if (!string.IsNullOrEmpty(method.Returns.FromParams))
                    {
                        // Handle composite values (like DateTime from year,month,day,hour,minute,second)
                        var paramNames = method.Returns.FromParams.Split(',');
                        var values = new List<object>();
                        foreach (var name in paramNames)
                        {
                            if (paramIndexMap.TryGetValue(name.Trim(), out var idx))
                            {
                                values.Add(args[idx]);
                            }
                        }

                        // Apply converter
                        if (method.Returns.Converter == "DateTimeComposite" && values.Count >= 6)
                        {
                            try
                            {
                                var year = Convert.ToInt32(values[0]);
                                var month = Convert.ToInt32(values[1]);
                                var day = Convert.ToInt32(values[2]);
                                var hour = Convert.ToInt32(values[3]);
                                var minute = Convert.ToInt32(values[4]);
                                var second = Convert.ToInt32(values[5]);

                                // Validate DateTime components
                                if (year < 1 || year > 9999 || month < 1 || month > 12 || day < 1 || day > 31)
                                {
                                    return OperationResult<T>.Fail($"Invalid DateTime values returned: {year}-{month:D2}-{day:D2} {hour:D2}:{minute:D2}:{second:D2}");
                                }

                                value = new DateTime(year, month, day, hour, minute, second);
                            }
                            catch (Exception ex)
                            {
                                return OperationResult<T>.Fail($"Failed to parse DateTime: {ex.Message}");
                            }
                        }
                        else
                        {
                            value = values.ToArray();
                        }
                    }

                    // Apply converter for non-composite values
                    if (value != null && !string.IsNullOrEmpty(method.Returns.Converter))
                    {
                        if (method.Returns.Converter == "Base64ToBytes" && value is string strValue)
                        {
                            value = Convert.FromBase64String(strValue);
                        }
                    }

                    if (value != null)
                    {
                        return OperationResult<T>.Ok((T)Convert.ChangeType(value, typeof(T)));
                    }
                }

                // Return the direct result if it matches
                if (result is T typedResult)
                {
                    return OperationResult<T>.Ok(typedResult);
                }

                return OperationResult<T>.Ok(default);
            }
            catch (Exception ex)
            {
                return OperationResult<T>.Fail(ex);
            }
        }

        private OperationResult<T> ExecuteWithMapping<T>(MethodMapping method, Dictionary<string, object> inputParams) where T : class, new()
        {
            try
            {
                EnableDevice(false);

                try
                {
                    var args = BuildArgumentsForMethod(method.ComMethod, method.Parameters, inputParams);
                    var paramIndexMap = BuildParamIndexMap(method.Parameters);

                    var result = InvokeComMethod(method.ComMethod ?? method.NativeFunction, args, method.Parameters);

                    if (result is bool boolResult && !boolResult)
                    {
                        return OperationResult<T>.Fail("Method returned false");
                    }

                    // Map result using mapping configuration
                    if (method.Mapping != null)
                    {
                        var obj = new T();
                        var type = typeof(T);

                        foreach (var kvp in method.Mapping)
                        {
                            var propName = kvp.Key;
                            var mapping = kvp.Value;

                            if (paramIndexMap.TryGetValue(mapping.NativeField, out var idx))
                            {
                                var value = args[idx];
                                if (value is StringBuilder sb)
                                    value = sb.ToString();

                                var prop = type.GetProperty(propName);
                                if (prop != null && value != null)
                                {
                                    var convertedValue = ConvertToPropertyType(value, prop.PropertyType);
                                    prop.SetValue(obj, convertedValue);
                                }
                            }
                        }

                        return OperationResult<T>.Ok(obj);
                    }

                    return OperationResult<T>.Fail("No mapping configured");
                }
                finally
                {
                    EnableDevice(true);
                }
            }
            catch (Exception ex)
            {
                try { EnableDevice(true); } catch { }
                return OperationResult<T>.Fail(ex);
            }
        }

        private object ConvertToPropertyType(object value, Type targetType)
        {
            if (value == null)
                return null;

            if (targetType.IsEnum)
            {
                return Enum.ToObject(targetType, Convert.ToInt32(value));
            }

            return Convert.ChangeType(value, targetType);
        }

        private object ExecuteMethod(MethodMapping method, Dictionary<string, object> inputParams)
        {
            var methodName = method.ComMethod ?? method.NativeFunction;
            var args = BuildArgumentsForMethod(methodName, method.Parameters, inputParams);
            return InvokeComMethod(methodName, args, method.Parameters);
        }

        private object InvokeComMethod(string methodName, object[] args, List<ParameterMapping> paramDefs = null)
        {
            var type = (Type)_comObject.GetType();

            // Create parameter modifiers - only mark Out/Ref parameters as by-ref
            ParameterModifier[] paramMods = null;
            if (args != null && args.Length > 0)
            {
                paramMods = new ParameterModifier[1];
                paramMods[0] = new ParameterModifier(args.Length);
                for (int i = 0; i < args.Length; i++)
                {
                    // Check if this parameter is Out/Ref from config
                    if (paramDefs != null && i < paramDefs.Count)
                    {
                        var dir = paramDefs[i].Direction;
                        paramMods[0][i] = dir == "Out" || dir == "Ref";
                    }
                    else
                    {
                        // Default: mark as by-ref if no config
                        paramMods[0][i] = true;
                    }
                }
            }

            return type.InvokeMember(
                methodName,
                BindingFlags.InvokeMethod,
                null,
                _comObject,
                args,
                paramMods,
                null,
                null);
        }

        private void EnableDevice(bool enable)
        {
            try
            {
                // Get method from configuration - NO HARDCODED METHOD NAMES
                var method = GetOperationMethod("device", "enableDevice");
                if (method != null && _configExecutor != null)
                {
                    var inputParams = new Dictionary<string, object> { { "enabled", enable } };
                    _configExecutor.Execute(method, inputParams);
                }
            }
            catch { }
        }

        private object[] BuildArgumentsForMethod(string methodName, List<ParameterMapping> paramDefs, Dictionary<string, object> inputParams)
        {
            if (paramDefs == null || paramDefs.Count == 0)
                return new object[0];

            inputParams = inputParams ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var args = new List<object>();

            foreach (var param in paramDefs)
            {
                object value = null;

                // Priority: fixedValue > inputParams > default
                if (param.FixedValue != null)
                {
                    value = param.FixedValue;
                }
                else if (inputParams.TryGetValue(param.Name, out var inputValue))
                {
                    value = inputValue;
                }
                else if (param.Default != null)
                {
                    value = param.Default;
                }

                // Convert to appropriate type
                value = ConvertToType(value, param.Type, param.Direction);
                args.Add(value);
            }

            return args.ToArray();
        }

        private Dictionary<string, int> BuildParamIndexMap(List<ParameterMapping> paramDefs)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (paramDefs == null) return map;

            for (int i = 0; i < paramDefs.Count; i++)
            {
                map[paramDefs[i].Name] = i;
            }
            return map;
        }

        private object ConvertToType(object value, string typeName, string direction)
        {
            // For Out/Ref parameters, create appropriate holders
            if (direction == "Out" || direction == "Ref")
            {
                switch (typeName?.ToLowerInvariant())
                {
                    case "stringbuilder":
                        return new StringBuilder(256);
                    case "string":
                        return value?.ToString() ?? "";
                    case "int":
                        return value != null ? Convert.ToInt32(value) : 0;
                    case "bool":
                        return value != null ? Convert.ToBoolean(value) : false;
                    default:
                        return value ?? "";
                }
            }

            // For input parameters
            if (value == null)
            {
                switch (typeName?.ToLowerInvariant())
                {
                    case "int": return 0;
                    case "bool": return false;
                    case "string": return "";
                    case "stringbuilder": return new StringBuilder(256);
                    default: return null;
                }
            }

            switch (typeName?.ToLowerInvariant())
            {
                case "int":
                    return Convert.ToInt32(value);
                case "bool":
                    return Convert.ToBoolean(value);
                case "string":
                    return value.ToString();
                case "stringbuilder":
                    return new StringBuilder(value.ToString());
                default:
                    return value;
            }
        }

        private void SetDeviceInfoProperty(DeviceInfo info, string propertyName, string value)
        {
            if (string.IsNullOrEmpty(propertyName) || value == null) return;

            var prop = typeof(DeviceInfo).GetProperty(propertyName);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(info, value);
            }
        }

        private OperationResult GetLastError(string defaultMessage)
        {
            try
            {
                int errorCode = 0;
                InvokeComMethod("GetLastError", new object[] { errorCode });
                return OperationResult.Fail($"{defaultMessage}. Error code: {errorCode}");
            }
            catch
            {
                return OperationResult.Fail(defaultMessage);
            }
        }

        #endregion

        public void Dispose()
        {
            if (_disposed) return;

            try
            {
                DisconnectAsync().Wait();
            }
            catch { }

            _comObject = null;
            _disposed = true;
        }
    }
}
