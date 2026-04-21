using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HAL.Configuration.Models;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Execution
{
    /// <summary>
    /// A truly configuration-driven executor that invokes methods based purely on
    /// configuration. NO vendor-specific hardcoded method names.
    /// </summary>
    public class ConfigDrivenExecutor
    {
        private readonly dynamic _comObject;
        private readonly Type _comType;
        private readonly ILogger _logger;
        private readonly int _machineNumber;

        public ConfigDrivenExecutor(dynamic comObject, int machineNumber, ILogger logger = null)
        {
            _comObject = comObject ?? throw new ArgumentNullException(nameof(comObject));
            _comType = comObject.GetType();
            _machineNumber = machineNumber;
            _logger = logger;
        }

        /// <summary>
        /// Execute a method mapping and return the result.
        /// </summary>
        public OperationResult Execute(MethodMapping mapping, Dictionary<string, object> inputParams = null)
        {
            if (mapping == null)
                return OperationResult.Fail("Method mapping is null");

            try
            {
                // Try primary method first
                var result = TryExecuteMethod(mapping, inputParams);

                // If failed and we have fallbacks, try them
                if (!result.Success && mapping.Fallback != null)
                {
                    _logger?.LogDebug("Primary method failed, trying fallback");
                    result = TryExecuteMethod(mapping.Fallback, inputParams);
                }

                // Try alternates if we have them and still failing
                if (!result.Success && mapping.Alternates != null)
                {
                    foreach (var alternate in mapping.Alternates)
                    {
                        _logger?.LogDebug("Trying alternate method");
                        result = TryExecuteMethod(alternate, inputParams);
                        if (result.Success) break;
                    }
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error executing method mapping");
                return OperationResult.Fail(ex);
            }
        }

        /// <summary>
        /// Execute a method mapping and return a typed result.
        /// </summary>
        public OperationResult<T> Execute<T>(MethodMapping mapping, Dictionary<string, object> inputParams = null)
        {
            if (mapping == null)
                return OperationResult<T>.Fail("Method mapping is null");

            try
            {
                var result = TryExecuteMethodWithResult<T>(mapping, inputParams);

                if (!result.Success && mapping.Fallback != null)
                {
                    _logger?.LogDebug("Primary method failed, trying fallback");
                    result = TryExecuteMethodWithResult<T>(mapping.Fallback, inputParams);
                }

                if (!result.Success && mapping.Alternates != null)
                {
                    foreach (var alternate in mapping.Alternates)
                    {
                        _logger?.LogDebug("Trying alternate method");
                        result = TryExecuteMethodWithResult<T>(alternate, inputParams);
                        if (result.Success) break;
                    }
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error executing method mapping");
                return OperationResult<T>.Fail(ex);
            }
        }

        /// <summary>
        /// Execute an iterator method and return a collection of mapped objects.
        /// </summary>
        public OperationResult<List<T>> ExecuteIterator<T>(MethodMapping mapping, Dictionary<string, object> inputParams = null) where T : new()
        {
            if (mapping == null)
                return OperationResult<List<T>>.Fail("Method mapping is null");

            var results = new List<T>();

            try
            {
                // Execute sequence (pre-calls)
                if (mapping.Sequence != null)
                {
                    foreach (var seqMethod in mapping.Sequence)
                    {
                        var seqResult = TryExecuteMethod(seqMethod, inputParams);
                        if (!seqResult.Success)
                        {
                            _logger?.LogDebug($"Sequence method failed: {seqResult.ErrorMessage}");
                        }
                    }
                }

                // Execute iterator
                if (mapping.Iterator != null)
                {
                    var iterResult = ExecuteIteratorInternal<T>(mapping.Iterator, inputParams);
                    if (iterResult.Success)
                    {
                        results.AddRange(iterResult.Data);
                    }
                    else if (mapping.Iterator.Fallback != null)
                    {
                        // Try fallback iterator
                        _logger?.LogDebug("Primary iterator failed, trying fallback");
                        iterResult = ExecuteIteratorInternal<T>(mapping.Iterator.Fallback, inputParams);
                        if (iterResult.Success)
                        {
                            results.AddRange(iterResult.Data);
                        }
                    }
                }

                // Execute finally (cleanup)
                if (mapping.Finally != null)
                {
                    TryExecuteMethod(mapping.Finally, inputParams);
                }

                return OperationResult<List<T>>.Ok(results);
            }
            catch (Exception ex)
            {
                // Always execute finally even on error
                if (mapping.Finally != null)
                {
                    try { TryExecuteMethod(mapping.Finally, inputParams); } catch { }
                }

                _logger?.LogError(ex, "Error executing iterator");
                return OperationResult<List<T>>.Fail(ex);
            }
        }

        /// <summary>
        /// Execute multiple methods and aggregate results into a single object.
        /// </summary>
        public OperationResult<T> ExecuteMultiple<T>(MethodMapping mapping, Dictionary<string, object> inputParams = null) where T : new()
        {
            if (mapping?.Multiple == null)
                return OperationResult<T>.Fail("No multiple methods configured");

            var result = new T();
            var resultType = typeof(T);

            foreach (var multiMethod in mapping.Multiple)
            {
                try
                {
                    var (success, outputParams) = InvokeMethod(multiMethod.ComMethod, multiMethod.Parameters, inputParams);

                    if (success && multiMethod.Mapping != null && !string.IsNullOrEmpty(multiMethod.Mapping.FromParam))
                    {
                        if (outputParams.TryGetValue(multiMethod.Mapping.FromParam, out var value))
                        {
                            var prop = resultType.GetProperty(multiMethod.Mapping.Property);
                            if (prop != null)
                            {
                                prop.SetValue(result, ConvertValue(value, prop.PropertyType));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug($"Multiple method {multiMethod.ComMethod} failed: {ex.Message}");
                }
            }

            return OperationResult<T>.Ok(result);
        }

        private OperationResult TryExecuteMethod(MethodMapping mapping, Dictionary<string, object> inputParams)
        {
            try
            {
                var methodName = mapping.ComMethod ?? mapping.NativeFunction;
                if (string.IsNullOrEmpty(methodName))
                    return OperationResult.Fail("No method name specified");

                var (success, outputParams) = InvokeMethod(methodName, mapping.Parameters, inputParams);

                if (success)
                    return OperationResult.Ok();

                return OperationResult.Fail($"Method {methodName} returned false");
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(ex);
            }
        }

        private OperationResult<T> TryExecuteMethodWithResult<T>(MethodMapping mapping, Dictionary<string, object> inputParams)
        {
            try
            {
                var methodName = mapping.ComMethod ?? mapping.NativeFunction;
                if (string.IsNullOrEmpty(methodName))
                    return OperationResult<T>.Fail("No method name specified");

                var (success, outputParams) = InvokeMethod(methodName, mapping.Parameters, inputParams);

                if (!success)
                    return OperationResult<T>.Fail($"Method {methodName} returned false");

                // Extract return value
                if (mapping.Returns != null)
                {
                    object value = null;

                    if (!string.IsNullOrEmpty(mapping.Returns.FromParam))
                    {
                        outputParams.TryGetValue(mapping.Returns.FromParam, out value);
                    }
                    else if (!string.IsNullOrEmpty(mapping.Returns.FromParams))
                    {
                        // Composite value (e.g., DateTime from multiple params)
                        value = BuildCompositeValue(mapping.Returns, outputParams);
                    }

                    if (value != null)
                    {
                        return OperationResult<T>.Ok((T)ConvertValue(value, typeof(T)));
                    }
                }

                return OperationResult<T>.Ok(default);
            }
            catch (Exception ex)
            {
                return OperationResult<T>.Fail(ex);
            }
        }

        private OperationResult<List<T>> ExecuteIteratorInternal<T>(IteratorMapping iterator, Dictionary<string, object> inputParams) where T : new()
        {
            var results = new List<T>();
            var methodName = iterator.ComMethod ?? iterator.NativeFunction;

            if (string.IsNullOrEmpty(methodName))
                return OperationResult<List<T>>.Fail("No iterator method name specified");

            try
            {
                // Build arguments and parameter modifiers for out/ref parameters
                var (args, paramMods, paramNames) = BuildIteratorArguments(iterator.Parameters, inputParams);

                while (true)
                {
                    var result = _comType.InvokeMember(
                        methodName,
                        BindingFlags.InvokeMethod,
                        null,
                        _comObject,
                        args,
                        paramMods,
                        null,
                        null);

                    if (result is bool boolResult && boolResult)
                    {
                        // Map output parameters to object
                        var item = MapIteratorResult<T>(args, paramNames, iterator.Mapping);
                        if (item != null)
                        {
                            results.Add(item);
                        }

                        // Reset ref/out arguments for next iteration
                        ResetIteratorArguments(args, iterator.Parameters);
                    }
                    else
                    {
                        break;
                    }
                }

                return OperationResult<List<T>>.Ok(results);
            }
            catch (Exception ex)
            {
                _logger?.LogDebug($"Iterator {methodName} failed: {ex.Message}");
                return OperationResult<List<T>>.Fail(ex);
            }
        }

        private (bool success, Dictionary<string, object> outputParams) InvokeMethod(
            string methodName,
            List<ParameterMapping> parameters,
            Dictionary<string, object> inputParams)
        {
            var outputParams = new Dictionary<string, object>();

            if (parameters == null || parameters.Count == 0)
            {
                // Simple method with no parameters
                var result = _comType.InvokeMember(
                    methodName,
                    BindingFlags.InvokeMethod,
                    null,
                    _comObject,
                    new object[0]);

                return (result is bool b ? b : true, outputParams);
            }

            // Build arguments
            var args = new object[parameters.Count];
            var paramMods = new ParameterModifier[1];
            paramMods[0] = new ParameterModifier(parameters.Count);

            for (int i = 0; i < parameters.Count; i++)
            {
                var param = parameters[i];

                // Set by-ref flag
                if (param.IsByRef)
                {
                    paramMods[0][i] = true;
                }

                // Get argument value
                args[i] = GetArgumentValue(param, inputParams);
            }

            // Invoke
            var invokeResult = _comType.InvokeMember(
                methodName,
                BindingFlags.InvokeMethod,
                null,
                _comObject,
                args,
                paramMods,
                null,
                null);

            // Extract output parameters
            for (int i = 0; i < parameters.Count; i++)
            {
                var param = parameters[i];
                if (param.IsByRef)
                {
                    outputParams[param.Name] = args[i];
                }
            }

            return (invokeResult is bool b2 ? b2 : true, outputParams);
        }

        private object GetArgumentValue(ParameterMapping param, Dictionary<string, object> inputParams)
        {
            // Fixed value takes precedence
            if (param.FixedValue != null)
            {
                return ConvertToType(param.FixedValue, param.Type);
            }

            // Check if special "machineNumber" parameter
            if (param.Name == "machineNumber")
            {
                return _machineNumber;
            }

            // Try to get from input params
            if (inputParams != null && inputParams.TryGetValue(param.Name, out var value))
            {
                return ConvertToType(value, param.Type);
            }

            // Use default or create default for type
            if (param.Default != null)
            {
                return ConvertToType(param.Default, param.Type);
            }

            // Return appropriate default for the type
            return GetDefaultForType(param.Type);
        }

        private object GetDefaultForType(string typeName)
        {
            switch (typeName?.ToLowerInvariant())
            {
                case "string":
                case "stringbuilder":
                    return "";
                case "int":
                case "int32":
                    return 0;
                case "bool":
                case "boolean":
                    return false;
                case "long":
                case "int64":
                    return 0L;
                case "double":
                    return 0.0;
                case "float":
                    return 0f;
                default:
                    return null;
            }
        }

        private object ConvertToType(object value, string typeName)
        {
            if (value == null) return GetDefaultForType(typeName);

            switch (typeName?.ToLowerInvariant())
            {
                case "string":
                    return value.ToString();
                case "stringbuilder":
                    return value.ToString();
                case "int":
                case "int32":
                    return Convert.ToInt32(value);
                case "bool":
                case "boolean":
                    return Convert.ToBoolean(value);
                case "long":
                case "int64":
                    return Convert.ToInt64(value);
                case "double":
                    return Convert.ToDouble(value);
                case "float":
                    return Convert.ToSingle(value);
                default:
                    return value;
            }
        }

        private object ConvertValue(object value, Type targetType)
        {
            if (value == null) return null;
            if (targetType.IsAssignableFrom(value.GetType())) return value;

            if (targetType == typeof(string))
                return value.ToString();
            if (targetType == typeof(int))
                return Convert.ToInt32(value);
            if (targetType == typeof(bool))
                return Convert.ToBoolean(value);
            if (targetType == typeof(long))
                return Convert.ToInt64(value);
            if (targetType == typeof(DateTime))
                return Convert.ToDateTime(value);

            return Convert.ChangeType(value, targetType);
        }

        private object BuildCompositeValue(ReturnMapping returns, Dictionary<string, object> outputParams)
        {
            if (string.IsNullOrEmpty(returns.FromParams)) return null;

            var paramNames = returns.FromParams.Split(',').Select(p => p.Trim()).ToArray();

            // Handle DateTime composite
            if (returns.Type?.ToLowerInvariant() == "datetime" || returns.Converter == "DateTimeComposite")
            {
                if (paramNames.Length >= 6)
                {
                    try
                    {
                        int year = outputParams.TryGetValue(paramNames[0], out var y) ? Convert.ToInt32(y) : 0;
                        int month = outputParams.TryGetValue(paramNames[1], out var mo) ? Convert.ToInt32(mo) : 0;
                        int day = outputParams.TryGetValue(paramNames[2], out var d) ? Convert.ToInt32(d) : 0;
                        int hour = outputParams.TryGetValue(paramNames[3], out var h) ? Convert.ToInt32(h) : 0;
                        int minute = outputParams.TryGetValue(paramNames[4], out var mi) ? Convert.ToInt32(mi) : 0;
                        int second = outputParams.TryGetValue(paramNames[5], out var s) ? Convert.ToInt32(s) : 0;

                        return new DateTime(year, month, day, hour, minute, second);
                    }
                    catch
                    {
                        return DateTime.MinValue;
                    }
                }
            }

            return null;
        }

        private (object[] args, ParameterModifier[] paramMods, string[] paramNames) BuildIteratorArguments(
            List<ParameterMapping> parameters,
            Dictionary<string, object> inputParams)
        {
            var args = new object[parameters.Count];
            var paramMods = new ParameterModifier[1];
            paramMods[0] = new ParameterModifier(parameters.Count);
            var paramNames = new string[parameters.Count];

            for (int i = 0; i < parameters.Count; i++)
            {
                var param = parameters[i];
                paramNames[i] = param.Name;

                if (param.IsByRef)
                {
                    paramMods[0][i] = true;
                }

                args[i] = GetArgumentValue(param, inputParams);
            }

            return (args, paramMods, paramNames);
        }

        private void ResetIteratorArguments(object[] args, List<ParameterMapping> parameters)
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                var param = parameters[i];
                if (param.IsByRef)
                {
                    args[i] = GetDefaultForType(param.Type);
                }
            }
        }

        private T MapIteratorResult<T>(object[] args, string[] paramNames, Dictionary<string, PropertyMapping> mapping) where T : new()
        {
            if (mapping == null) return default;

            var item = new T();
            var itemType = typeof(T);

            foreach (var kvp in mapping)
            {
                var propertyName = kvp.Key;
                var propMapping = kvp.Value;

                var prop = itemType.GetProperty(propertyName);
                if (prop == null) continue;

                // Handle composite fields
                if (!string.IsNullOrEmpty(propMapping.NativeField) && propMapping.NativeField.Contains(","))
                {
                    var fieldNames = propMapping.NativeField.Split(',').Select(f => f.Trim()).ToArray();
                    var values = new List<object>();

                    foreach (var fieldName in fieldNames)
                    {
                        var idx = Array.IndexOf(paramNames, fieldName);
                        if (idx >= 0)
                        {
                            values.Add(args[idx]);
                        }
                    }

                    if (propMapping.Converter == "DateTimeComposite" && values.Count >= 6)
                    {
                        try
                        {
                            var dt = new DateTime(
                                Convert.ToInt32(values[0]),
                                Convert.ToInt32(values[1]),
                                Convert.ToInt32(values[2]),
                                Convert.ToInt32(values[3]),
                                Convert.ToInt32(values[4]),
                                Convert.ToInt32(values[5]));
                            prop.SetValue(item, dt);
                        }
                        catch { }
                    }
                }
                else
                {
                    // Single field mapping
                    var idx = Array.IndexOf(paramNames, propMapping.NativeField);
                    if (idx >= 0)
                    {
                        var value = args[idx];
                        if (value != null)
                        {
                            prop.SetValue(item, ConvertValue(value, prop.PropertyType));
                        }
                    }
                }
            }

            return item;
        }
    }
}
