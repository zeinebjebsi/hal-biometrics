using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using HAL.Configuration.Models;
using HAL.Core.Models;
using HAL.Core.Results;
using HAL.Runtime.Extensions;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Adapters
{
    /// <summary>
    /// Configuration-driven SDK invoker that reads method mappings from JSON
    /// and dynamically invokes native functions via P/Invoke.
    /// </summary>
    public class SdkInvoker : IDisposable
    {
        private readonly SdkDefinition _config;
        private readonly NativeInvoker _nativeInvoker;
        private readonly ILogger _logger;
        private readonly Dictionary<string, ITypeConverter> _typeConverters;
        private readonly Dictionary<string, Type> _delegateTypeCache;
        private readonly ModuleBuilder _moduleBuilder;
        private IntPtr _handle;
        private bool _disposed;

        public IntPtr Handle => _handle;
        public bool IsConnected => _handle != IntPtr.Zero;

        public SdkInvoker(SdkDefinition config, ILogger logger = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _nativeInvoker = new NativeInvoker(config);
            _typeConverters = new Dictionary<string, ITypeConverter>();
            _delegateTypeCache = new Dictionary<string, Type>();

            // Create dynamic assembly for delegate types
            var assemblyName = new AssemblyName("HAL.Runtime.DynamicDelegates");
            var assemblyBuilder = AppDomain.CurrentDomain.DefineDynamicAssembly(
                assemblyName, AssemblyBuilderAccess.Run);
            _moduleBuilder = assemblyBuilder.DefineDynamicModule("DelegatesModule");
        }

        public void Initialize(string libraryPath = null)
        {
            _nativeInvoker.LoadLibrary(libraryPath);
        }

        public void RegisterTypeConverter(string name, ITypeConverter converter)
        {
            _typeConverters[name] = converter;
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port)
        {
            return ConnectAsync(ipAddress, port, null);
        }

        public Task<OperationResult> ConnectAsync(string ipAddress, int port, IDictionary<string, object> options)
        {
            return Task.Run(() =>
            {
                try
                {
                    // Execute pre-connect methods defined in config (e.g., setPassword)
                    ExecutePreConnectMethods(options);

                    var connectMethod = _config.Connection?.Methods?.GetValueOrDefault("connect");
                    if (connectMethod == null)
                        return OperationResult.Fail("Connect method not configured");

                    var parameters = BuildConnectionParameters(ipAddress, port, options);
                    var result = InvokeNativeMethod(connectMethod, parameters);

                    if (result is IntPtr ptr && ptr != IntPtr.Zero)
                    {
                        _handle = ptr;
                        return OperationResult.Ok();
                    }
                    else if (result is bool boolResult && boolResult)
                    {
                        return OperationResult.Ok();
                    }

                    return OperationResult.Fail("Connection failed");
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Connection failed");
                    return OperationResult.Fail(ex);
                }
            });
        }

        /// <summary>
        /// Connects via serial port (RS232/RS485).
        /// This is a future-facing method stub for non-TCP connections.
        /// </summary>
        public Task<OperationResult> ConnectSerialAsync(string portName, int baudRate, IDictionary<string, object> options)
        {
            // Serial connection support is adapter-specific and requires
            // configuration in the SDK definition under connection.serial section
            _logger?.LogWarning("Serial connection attempted - not yet supported for this adapter");
            return Task.FromResult(OperationResult.Fail("Serial connection is not supported by this adapter. Use TCP/IP connection."));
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
                    InvokeNativeMethod(method, methodParams);
                }
            }
        }

        public Task<OperationResult> DisconnectAsync()
        {
            return Task.Run(() =>
            {
                try
                {
                    if (!IsConnected)
                        return OperationResult.Ok();

                    var disconnectMethod = _config.Connection?.Methods?.GetValueOrDefault("disconnect");
                    if (disconnectMethod != null)
                    {
                        var parameters = new Dictionary<string, object> { { "handle", _handle } };
                        InvokeNativeMethod(disconnectMethod, parameters);
                    }

                    _handle = IntPtr.Zero;
                    return OperationResult.Ok();
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Disconnect failed");
                    return OperationResult.Fail(ex);
                }
            });
        }

        public Task<OperationResult<T>> InvokeAsync<T>(string section, string operation, Dictionary<string, object> parameters)
        {
            return Task.Run(() =>
            {
                try
                {
                    var methodMapping = GetMethodMapping(section, operation);
                    if (methodMapping == null)
                        return OperationResult<T>.Fail($"Method not found: {section}.{operation}");

                    parameters = parameters ?? new Dictionary<string, object>();
                    parameters["handle"] = _handle;

                    // Handle output buffer parameter
                    IntPtr buffer = IntPtr.Zero;
                    var hasBuffer = methodMapping.Parameters?.Any(p => p.Direction == "Out" && p.Type == "IntPtr") ?? false;
                    if (hasBuffer)
                    {
                        parameters["buffer"] = buffer;
                    }

                    var result = InvokeNativeMethod(methodMapping, parameters);

                    // Get the buffer back if it was modified
                    if (hasBuffer && parameters.TryGetValue("buffer", out var bufferValue))
                    {
                        buffer = bufferValue is IntPtr ptr ? ptr : IntPtr.Zero;
                    }

                    var converted = ConvertResult<T>(section, methodMapping, result, buffer);

                    return OperationResult<T>.Ok(converted);
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Invoke failed: {Section}.{Operation}", section, operation);
                    return OperationResult<T>.Fail(ex);
                }
            });
        }

        public Task<OperationResult> InvokeAsync(string section, string operation, Dictionary<string, object> parameters)
        {
            return Task.Run(() =>
            {
                try
                {
                    var methodMapping = GetMethodMapping(section, operation);
                    if (methodMapping == null)
                        return OperationResult.Fail($"Method not found: {section}.{operation}");

                    parameters = parameters ?? new Dictionary<string, object>();
                    parameters["handle"] = _handle;

                    var result = InvokeNativeMethod(methodMapping, parameters);

                    if (IsSuccessResult(methodMapping, result))
                        return OperationResult.Ok();

                    return OperationResult.Fail("Operation failed");
                }
                catch (Exception ex)
                {
                    _logger?.LogError(ex, "Invoke failed: {Section}.{Operation}", section, operation);
                    return OperationResult.Fail(ex);
                }
            });
        }

        private MethodMapping GetMethodMapping(string section, string operation)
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
                case "connection":
                    return _config.Connection?.Methods?.GetValueOrDefault(operation);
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
                    opSection = _config.Cards;
                    break;
                case "alarms":
                    opSection = _config.Alarms;
                    break;
                case "statistics":
                    opSection = _config.Statistics;
                    break;
                case "device":
                    opSection = _config.Device;
                    break;
                case "events":
                    if (_config.Events?.RealTime != null)
                    {
                        if (operation == "enable" || operation == _config.Events.RealTime.EnableMethod)
                            return new MethodMapping { NativeFunction = _config.Events.RealTime.EnableMethod };
                        if (operation == "disable" || operation == _config.Events.RealTime.DisableMethod)
                            return new MethodMapping { NativeFunction = _config.Events.RealTime.DisableMethod };
                    }
                    return null;
            }

            return opSection?.Methods?.GetValueOrDefault(operation);
        }

        private Dictionary<string, object> BuildConnectionParameters(string ipAddress, int port, IDictionary<string, object> options)
        {
            var parameters = new Dictionary<string, object>
            {
                { "ipAddress", ipAddress },
                { "ip", ipAddress },
                { "port", port }
            };

            // Merge all provided options into parameters
            if (options != null)
            {
                foreach (var opt in options)
                {
                    parameters[opt.Key] = opt.Value;
                }
            }

            if (_config.Connection?.ConnectionString != null)
            {
                var format = _config.Connection.ConnectionString.Format;
                var connStr = format
                    .Replace("{ip}", ipAddress)
                    .Replace("{ipAddress}", ipAddress)
                    .Replace("{port}", port.ToString());

                // Process any placeholders from options and config-defined parameters
                if (_config.Connection.ConnectionString.Parameters != null)
                {
                    foreach (var param in _config.Connection.ConnectionString.Parameters)
                    {
                        var placeholder = $"{{{param.Name}}}";
                        if (connStr.Contains(placeholder))
                        {
                            var value = options?.GetValueOrDefault(param.Name)?.ToString()
                                       ?? param.Default?.ToString()
                                       ?? "";
                            connStr = connStr.Replace(placeholder, value);
                        }
                    }
                }

                // Append additional options to connection string if they're defined
                if (options != null)
                {
                    foreach (var opt in options)
                    {
                        // Don't re-add ip/port since they're already in the format
                        if (opt.Key == "ip" || opt.Key == "ipAddress" || opt.Key == "port")
                            continue;
                        // Append option to connection string
                        connStr += $",{opt.Key}={opt.Value}";
                    }
                }

                parameters["connectionString"] = connStr;
            }

            return parameters;
        }

        private object InvokeNativeMethod(MethodMapping mapping, Dictionary<string, object> parameters)
        {
            var nativeFunction = mapping.NativeFunction;
            var funcDef = _config.NativeFunctions?.GetValueOrDefault(nativeFunction);

            if (funcDef == null)
                throw new InvalidOperationException($"Native function not defined: {nativeFunction}");

            var args = PrepareArguments(mapping, funcDef, parameters);
            var delegateType = GetOrCreateDelegateType(funcDef);

            _logger?.LogDebug("Invoking {Function} with {ArgCount} arguments", nativeFunction, args.Length);

            var result = _nativeInvoker.Invoke(funcDef.EntryPoint ?? nativeFunction, delegateType, args);

            // Update output parameters
            UpdateOutputParameters(funcDef, args, parameters);

            return result;
        }

        private object[] PrepareArguments(MethodMapping mapping, NativeFunctionDef funcDef, Dictionary<string, object> parameters)
        {
            var args = new List<object>();

            foreach (var nativeParam in funcDef.Parameters ?? new List<NativeParamDef>())
            {
                var methodParam = mapping.Parameters?.FirstOrDefault(p =>
                    p.NativeParam == nativeParam.Name || p.Name == nativeParam.Name);

                object value = null;

                if (methodParam != null)
                {
                    if (methodParam.FixedValue != null)
                    {
                        value = methodParam.FixedValue;
                    }
                    else if (parameters.TryGetValue(methodParam.Name, out var paramValue))
                    {
                        value = paramValue;
                    }
                    else if (methodParam.Default != null)
                    {
                        value = methodParam.Default;
                    }
                }
                else if (parameters.TryGetValue(nativeParam.Name, out var directValue))
                {
                    value = directValue;
                }

                if (value == null)
                {
                    value = GetDefaultForType(nativeParam.Type);
                }

                if (methodParam != null && !string.IsNullOrEmpty(methodParam.Converter) &&
                    _typeConverters.TryGetValue(methodParam.Converter, out var converter))
                {
                    value = converter.Convert(value, nativeParam.Type);
                }

                args.Add(ConvertToNativeType(value, nativeParam.Type, nativeParam.Direction == "Ref"));
            }

            return args.ToArray();
        }

        private void UpdateOutputParameters(NativeFunctionDef funcDef, object[] args, Dictionary<string, object> parameters)
        {
            for (int i = 0; i < (funcDef.Parameters?.Count ?? 0); i++)
            {
                var param = funcDef.Parameters[i];
                if (param.Direction == "Ref" || param.Direction == "Out")
                {
                    parameters[param.Name] = args[i];
                }
            }
        }

        private object ConvertToNativeType(object value, string typeName, bool isRef = false)
        {
            if (value == null)
            {
                switch (typeName?.ToLowerInvariant())
                {
                    case "intptr": return IntPtr.Zero;
                    case "int": return 0;
                    case "string": return "";
                    default: return null;
                }
            }

            switch (typeName?.ToLowerInvariant())
            {
                case "int":
                case "int32":
                    return Convert.ToInt32(value);
                case "string":
                    return value.ToString();
                case "bool":
                case "boolean":
                    return Convert.ToBoolean(value);
                case "intptr":
                case "handle":
                    return value is IntPtr ptr ? ptr : IntPtr.Zero;
                case "byte[]":
                    return value as byte[] ?? new byte[0];
                default:
                    return value;
            }
        }

        private object GetDefaultForType(string typeName)
        {
            switch (typeName?.ToLowerInvariant())
            {
                case "int":
                case "int32":
                    return 0;
                case "string":
                    return string.Empty;
                case "bool":
                case "boolean":
                    return false;
                case "intptr":
                case "handle":
                    return IntPtr.Zero;
                default:
                    return null;
            }
        }

        private T ConvertResult<T>(string section, MethodMapping mapping, object result, IntPtr buffer)
        {
            if (result == null && buffer == IntPtr.Zero)
                return default;

            if (result is T typedResult)
                return typedResult;

            // Handle collection results
            if (typeof(T).IsGenericType &&
                typeof(T).GetGenericTypeDefinition() == typeof(IEnumerable<>))
            {
                var elementType = typeof(T).GetGenericArguments()[0];
                return (T)ParseCollectionResult(section, buffer, elementType);
            }

            // Handle DeviceInfo
            if (typeof(T) == typeof(DeviceInfo))
            {
                return (T)(object)ParseDeviceInfo(buffer);
            }

            // Handle simple type conversions
            var returnMapping = mapping.Returns;
            if (returnMapping != null && !string.IsNullOrEmpty(returnMapping.Converter))
            {
                if (_typeConverters.TryGetValue(returnMapping.Converter, out var converter))
                {
                    return (T)converter.Convert(result, typeof(T).Name);
                }
            }

            try
            {
                return (T)Convert.ChangeType(result, typeof(T));
            }
            catch
            {
                return default;
            }
        }

        private object ParseCollectionResult(string section, IntPtr buffer, Type elementType)
        {
            var listType = typeof(List<>).MakeGenericType(elementType);
            var list = (System.Collections.IList)Activator.CreateInstance(listType);

            if (buffer != IntPtr.Zero)
            {
                try
                {
                    var data = Marshal.PtrToStringAnsi(buffer);
                    if (!string.IsNullOrEmpty(data))
                    {
                        var items = ParseTableData(section, data, elementType);
                        foreach (var item in items)
                        {
                            list.Add(item);
                        }
                    }
                }
                finally
                {
                    FreeNativeBuffer(buffer);
                }
            }

            return list;
        }

        private IEnumerable<object> ParseTableData(string section, string data, Type elementType)
        {
            var results = new List<object>();
            var lines = data.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

            // Get field mappings - try capability-based config first, then legacy sections
            Dictionary<string, PropertyMapping> fieldMappings = null;

            // Check if section is a capability ID (contains dot notation)
            if (section.Contains("."))
            {
                var capability = _config.GetCapability(section);
                fieldMappings = capability?.FieldMappings;
            }
            else
            {
                // Fall back to legacy section lookup
                OperationSection opSection = null;
                switch (section.ToLowerInvariant())
                {
                    case "users":
                        opSection = _config.Users;
                        break;
                    case "attendance":
                        opSection = _config.Attendance;
                        break;
                    case "doors":
                        opSection = _config.Doors;
                        break;
                    case "accesscontrol":
                        opSection = _config.AccessControl;
                        break;
                    case "biometrics":
                        opSection = _config.Biometrics;
                        break;
                    case "cards":
                        opSection = _config.Cards;
                        break;
                    case "alarms":
                        opSection = _config.Alarms;
                        break;
                    case "statistics":
                        opSection = _config.Statistics;
                        break;
                    case "device":
                        opSection = _config.Device;
                        break;
                }
                fieldMappings = opSection?.FieldMappings;
            }

            foreach (var line in lines)
            {
                var fields = ParseFieldValues(line);
                var item = CreateItemFromFields(elementType, fields, fieldMappings);
                if (item != null)
                {
                    results.Add(item);
                }
            }

            return results;
        }

        private Dictionary<string, string> ParseFieldValues(string line)
        {
            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var parts = line.Split(',');

            foreach (var part in parts)
            {
                var kvp = part.Split(new[] { '=' }, 2);
                if (kvp.Length == 2)
                {
                    fields[kvp[0].Trim()] = kvp[1].Trim();
                }
            }

            return fields;
        }

        private object CreateItemFromFields(Type elementType, Dictionary<string, string> fields, Dictionary<string, PropertyMapping> fieldMappings)
        {
            var item = Activator.CreateInstance(elementType);

            if (fieldMappings != null)
            {
                foreach (var mapping in fieldMappings)
                {
                    var property = elementType.GetProperty(mapping.Key);
                    if (property != null && fields.TryGetValue(mapping.Value.NativeField, out var value))
                    {
                        var convertedValue = ConvertFieldValue(value, mapping.Value.Type, mapping.Value.Converter);
                        try
                        {
                            if (property.PropertyType.IsEnum)
                            {
                                property.SetValue(item, Enum.ToObject(property.PropertyType, Convert.ToInt32(convertedValue)));
                            }
                            else
                            {
                                property.SetValue(item, Convert.ChangeType(convertedValue, property.PropertyType));
                            }
                        }
                        catch { }
                    }
                }
            }
            else
            {
                foreach (var field in fields)
                {
                    var property = elementType.GetProperty(field.Key);
                    if (property != null)
                    {
                        try
                        {
                            var value = Convert.ChangeType(field.Value, property.PropertyType);
                            property.SetValue(item, value);
                        }
                        catch { }
                    }
                }
            }

            return item;
        }

        private object ConvertFieldValue(string value, string type, string converter)
        {
            if (string.IsNullOrEmpty(value))
                return GetDefaultForType(type);

            if (!string.IsNullOrEmpty(converter))
            {
                if (converter == "UnixTimestamp" && long.TryParse(value, out var timestamp))
                {
                    return DateTimeOffset.FromUnixTimeSeconds(timestamp).LocalDateTime;
                }

                if (_typeConverters.TryGetValue(converter, out var conv))
                {
                    return conv.Convert(value, type);
                }
            }

            switch (type?.ToLowerInvariant())
            {
                case "int":
                    return int.TryParse(value, out var i) ? i : 0;
                case "long":
                    return long.TryParse(value, out var l) ? l : 0L;
                case "bool":
                    return value == "1" || value.ToLower() == "true";
                case "datetime":
                    return DateTime.TryParse(value, out var dt) ? dt : DateTime.MinValue;
                default:
                    return value;
            }
        }

        private DeviceInfo ParseDeviceInfo(IntPtr buffer)
        {
            var info = new DeviceInfo { Manufacturer = _config.Sdk?.Name };

            if (buffer != IntPtr.Zero)
            {
                try
                {
                    var data = Marshal.PtrToStringAnsi(buffer);
                    if (!string.IsNullOrEmpty(data))
                    {
                        var fields = ParseFieldValues(data);
                        if (fields.TryGetValue("SerialNumber", out var serial))
                            info.SerialNumber = serial;
                        if (fields.TryGetValue("MAC", out var mac))
                            info.MacAddress = mac;
                        if (fields.TryGetValue("FirmwareVersion", out var fw))
                            info.FirmwareVersion = fw;
                        if (fields.TryGetValue("ProductName", out var model))
                            info.Model = model;
                    }
                }
                finally
                {
                    FreeNativeBuffer(buffer);
                }
            }

            return info;
        }

        private void FreeNativeBuffer(IntPtr buffer)
        {
            if (buffer == IntPtr.Zero) return;

            try
            {
                var freeFunc = _config.NativeFunctions?.GetValueOrDefault("FreeData");
                if (freeFunc != null)
                {
                    var delegateType = GetOrCreateDelegateType(freeFunc);
                    _nativeInvoker.Invoke(freeFunc.EntryPoint ?? "FreeData", delegateType, buffer);
                }
            }
            catch { }
        }

        private bool IsSuccessResult(MethodMapping mapping, object result)
        {
            var returnMapping = mapping.Returns;
            if (returnMapping == null)
                return result != null;

            if (!string.IsNullOrEmpty(returnMapping.SuccessCondition))
            {
                return EvaluateCondition(returnMapping.SuccessCondition, result);
            }

            if (returnMapping.SuccessValue != null)
            {
                return Equals(result, Convert.ChangeType(returnMapping.SuccessValue, result.GetType()));
            }

            if (result is bool boolResult)
                return boolResult;

            if (result is int intResult)
                return intResult >= 0;

            if (result is IntPtr ptrResult)
                return ptrResult != IntPtr.Zero;

            return result != null;
        }

        private bool EvaluateCondition(string condition, object result)
        {
            condition = condition.Trim();

            if (condition.StartsWith(">="))
            {
                var value = int.Parse(condition.Substring(2).Trim());
                return Convert.ToInt32(result) >= value;
            }
            if (condition.StartsWith(">"))
            {
                var value = int.Parse(condition.Substring(1).Trim());
                return Convert.ToInt32(result) > value;
            }
            if (condition.StartsWith("!="))
            {
                var right = condition.Substring(2).Trim();
                if (right == "IntPtr.Zero" && result is IntPtr ptr)
                    return ptr != IntPtr.Zero;
                return !Equals(result?.ToString(), right);
            }
            if (condition.StartsWith("=="))
            {
                var right = condition.Substring(2).Trim();
                return Equals(result?.ToString(), right);
            }

            return true;
        }

        private Type GetOrCreateDelegateType(NativeFunctionDef funcDef)
        {
            var key = $"{funcDef.EntryPoint}_{string.Join("_", funcDef.Parameters?.Select(p => p.Type) ?? Enumerable.Empty<string>())}";
            if (_delegateTypeCache.TryGetValue(key, out var cached))
                return cached;

            var delegateType = CreateDelegateType(funcDef);
            _delegateTypeCache[key] = delegateType;
            return delegateType;
        }

        private Type CreateDelegateType(NativeFunctionDef funcDef)
        {
            var returnType = GetClrType(funcDef.ReturnType);
            var paramTypes = funcDef.Parameters?
                .Select(p => GetClrType(p.Type, p.Direction == "Ref"))
                .ToArray() ?? Type.EmptyTypes;

            var typeName = $"Delegate_{funcDef.EntryPoint ?? "Func"}_{Guid.NewGuid():N}";

            var typeBuilder = _moduleBuilder.DefineType(
                typeName,
                TypeAttributes.Class | TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.AnsiClass | TypeAttributes.AutoClass,
                typeof(MulticastDelegate));

            var callingConvention = GetCallingConvention(_config.Sdk?.CallingConvention);
            var attrConstructor = typeof(UnmanagedFunctionPointerAttribute).GetConstructor(new[] { typeof(CallingConvention) });
            var attrBuilder = new CustomAttributeBuilder(attrConstructor, new object[] { callingConvention });
            typeBuilder.SetCustomAttribute(attrBuilder);

            var ctorBuilder = typeBuilder.DefineConstructor(
                MethodAttributes.RTSpecialName | MethodAttributes.HideBySig | MethodAttributes.Public,
                CallingConventions.Standard,
                new[] { typeof(object), typeof(IntPtr) });
            ctorBuilder.SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            var invokeBuilder = typeBuilder.DefineMethod(
                "Invoke",
                MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual,
                returnType,
                paramTypes);
            invokeBuilder.SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

            return typeBuilder.CreateType();
        }

        private Type GetClrType(string typeName, bool isRef = false)
        {
            Type baseType;
            switch (typeName?.ToLowerInvariant())
            {
                case "void": baseType = typeof(void); break;
                case "int":
                case "int32": baseType = typeof(int); break;
                case "uint":
                case "uint32": baseType = typeof(uint); break;
                case "long":
                case "int64": baseType = typeof(long); break;
                case "bool":
                case "boolean": baseType = typeof(bool); break;
                case "string": baseType = typeof(string); break;
                case "intptr":
                case "handle": baseType = typeof(IntPtr); break;
                case "byte[]": baseType = typeof(byte[]); break;
                default: baseType = typeof(IntPtr); break;
            }

            return isRef ? baseType.MakeByRefType() : baseType;
        }

        private CallingConvention GetCallingConvention(string convention)
        {
            switch (convention?.ToLowerInvariant())
            {
                case "cdecl": return CallingConvention.Cdecl;
                case "stdcall": return CallingConvention.StdCall;
                case "thiscall": return CallingConvention.ThisCall;
                case "fastcall": return CallingConvention.FastCall;
                default: return CallingConvention.StdCall;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;

            DisconnectAsync().Wait();
            _nativeInvoker?.Dispose();
            _disposed = true;
        }
    }

    public interface ITypeConverter
    {
        object Convert(object value, string targetType);
    }
}
