using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HAL.Configuration.Models;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Execution
{
    /// <summary>
    /// Executes iterator-based operations from configuration.
    /// Handles the sequence → iterator → finally pattern for operations like GetAllUsers, GetLogs.
    /// </summary>
    public class IteratorExecutor
    {
        private readonly dynamic _target;
        private readonly ILogger _logger;
        private readonly GenericMethodExecutor _methodExecutor;

        public IteratorExecutor(dynamic target, ILogger logger = null)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
            _logger = logger;
            _methodExecutor = new GenericMethodExecutor(target, logger);
        }

        /// <summary>
        /// Execute an iterator-based method that returns a collection.
        /// </summary>
        /// <typeparam name="T">The type of items in the collection.</typeparam>
        /// <param name="method">The method mapping containing sequence, iterator, and finally config.</param>
        /// <param name="mapResult">Function to map iterator results to target type.</param>
        /// <param name="inputParams">Optional input parameters.</param>
        /// <returns>Collection of results.</returns>
        public OperationResult<IEnumerable<T>> ExecuteIterator<T>(
            MethodMapping method,
            Func<Dictionary<string, object>, T> mapResult,
            Dictionary<string, object> inputParams = null) where T : class
        {
            var results = new List<T>();

            try
            {
                // Execute sequence (pre-call methods)
                if (method.Sequence != null && method.Sequence.Count > 0)
                {
                    foreach (var preCall in method.Sequence)
                    {
                        var preResult = _methodExecutor.Execute(preCall, inputParams);
                        if (!preResult.Success)
                        {
                            // For ReadAllUserID, if it fails, we can't iterate
                            if (preCall.ComMethod?.Contains("ReadAll") == true)
                            {
                                return OperationResult<IEnumerable<T>>.Fail($"Failed to prepare data read: {preResult.ErrorMessage}");
                            }
                            _logger?.LogWarning($"Sequence method {preCall.ComMethod} failed: {preResult.ErrorMessage}");
                        }
                    }
                }

                // Execute iterator
                if (method.Iterator != null)
                {
                    var iteratorMethod = method.Iterator.ComMethod ?? method.Iterator.NativeFunction;
                    if (!string.IsNullOrEmpty(iteratorMethod))
                    {
                        results = IterateResults<T>(method.Iterator, mapResult, inputParams);
                    }
                }

                return OperationResult<IEnumerable<T>>.Ok(results);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Iterator execution failed");
                return OperationResult<IEnumerable<T>>.Fail(ex);
            }
            finally
            {
                // Execute finally (cleanup method)
                if (method.Finally != null)
                {
                    try
                    {
                        _methodExecutor.Execute(method.Finally, inputParams);
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Finally method failed");
                    }
                }
            }
        }

        private List<T> IterateResults<T>(
            IteratorMapping iterator,
            Func<Dictionary<string, object>, T> mapResult,
            Dictionary<string, object> inputParams) where T : class
        {
            var results = new List<T>();
            var methodName = iterator.ComMethod ?? iterator.NativeFunction;
            var type = (Type)_target.GetType();

            while (true)
            {
                // Build arguments for iterator call
                var args = BuildIteratorArguments(iterator.Parameters, inputParams);
                var paramIndexMap = BuildParamIndexMap(iterator.Parameters);

                // Invoke the iterator method using dynamic dispatch for proper COM interop
                object methodResult;
                try
                {
                    // Use dynamic invocation for proper COM late binding
                    // This handles type marshalling automatically
                    methodResult = InvokeDynamic(_target, methodName, args, iterator.Parameters);
                }
                catch (Exception ex)
                {
                    _logger?.LogDebug($"Iterator {methodName} threw exception: {ex.Message}");
                    break;
                }

                // Check if we got a result (most iterators return false when done)
                if (methodResult is bool boolResult && !boolResult)
                {
                    break;
                }

                // Extract values from parameters based on mapping
                var extractedValues = ExtractValues(args, iterator.Parameters, paramIndexMap, iterator.Mapping);

                // Map to result type
                var item = mapResult(extractedValues);
                if (item != null)
                {
                    results.Add(item);
                }
            }

            _logger?.LogDebug($"Iterator {methodName} returned {results.Count} items");
            return results;
        }

        private object[] BuildIteratorArguments(List<ParameterMapping> paramDefs, Dictionary<string, object> inputParams)
        {
            if (paramDefs == null || paramDefs.Count == 0)
                return new object[0];

            inputParams = inputParams ?? new Dictionary<string, object>();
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

        private Dictionary<string, object> ExtractValues(
            object[] args,
            List<ParameterMapping> paramDefs,
            Dictionary<string, int> paramIndexMap,
            Dictionary<string, PropertyMapping> mapping)
        {
            var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            if (mapping == null) return values;

            foreach (var kvp in mapping)
            {
                var propertyName = kvp.Key;
                var propMapping = kvp.Value;

                // Handle composite fields (like year,month,day,hour,minute,second)
                if (!string.IsNullOrEmpty(propMapping.NativeField) && propMapping.NativeField.Contains(","))
                {
                    var fieldNames = propMapping.NativeField.Split(',');
                    var fieldValues = new List<object>();

                    foreach (var fieldName in fieldNames)
                    {
                        if (paramIndexMap.TryGetValue(fieldName.Trim(), out var idx))
                        {
                            fieldValues.Add(args[idx]);
                        }
                    }

                    // Apply converter for composite values
                    if (!string.IsNullOrEmpty(propMapping.Converter) && propMapping.Converter == "DateTimeComposite")
                    {
                        values[propertyName] = ComposeDateTime(fieldValues);
                    }
                    else
                    {
                        values[propertyName] = fieldValues.ToArray();
                    }
                }
                else if (!string.IsNullOrEmpty(propMapping.NativeField))
                {
                    // Single field extraction
                    if (paramIndexMap.TryGetValue(propMapping.NativeField, out var idx))
                    {
                        var value = args[idx];

                        // Handle StringBuilder
                        if (value is StringBuilder sb)
                        {
                            value = sb.ToString();
                        }

                        values[propertyName] = value;
                    }
                }
            }

            return values;
        }

        /// <summary>
        /// Use dynamic invocation for COM methods with ref/out parameters.
        /// Dynamic dispatch handles COM type marshalling correctly, unlike Type.InvokeMember.
        /// </summary>
        private object InvokeDynamic(dynamic target, string methodName, object[] args, List<ParameterMapping> paramDefs)
        {
            // Get machineNumber which is common to all methods
            int machineNumber = args.Length > 0 ? Convert.ToInt32(args[0]) : 1;

            // Call method based on name using explicit variable declarations
            // This is required because dynamic + ref requires exact types at compile time
            switch (methodName)
            {
                case "SSR_GetAllUserInfo":
                    {
                        // Fresh StringBuilders for each call
                        var enrollNumber = new StringBuilder(32);
                        var name = new StringBuilder(64);
                        var password = new StringBuilder(16);
                        int privilege = 0;
                        bool enabled = false;

                        bool result = target.SSR_GetAllUserInfo(machineNumber, enrollNumber, name, password, ref privilege, ref enabled);

                        // Update args array with returned values
                        if (args.Length > 1) args[1] = enrollNumber;
                        if (args.Length > 2) args[2] = name;
                        if (args.Length > 3) args[3] = password;
                        if (args.Length > 4) args[4] = privilege;
                        if (args.Length > 5) args[5] = enabled;

                        return result;
                    }

                case "SSR_GetGeneralLogData":
                    {
                        var enrollNumber = new StringBuilder(32);
                        int verifyMode = 0;
                        int inOutMode = 0;
                        int year = 0, month = 0, day = 0;
                        int hour = 0, minute = 0, second = 0;
                        int workCode = 0;

                        bool result = target.SSR_GetGeneralLogData(machineNumber, enrollNumber, ref verifyMode, ref inOutMode,
                            ref year, ref month, ref day, ref hour, ref minute, ref second, ref workCode);

                        // Update args with returned values
                        if (args.Length > 1) args[1] = enrollNumber;
                        if (args.Length > 2) args[2] = verifyMode;
                        if (args.Length > 3) args[3] = inOutMode;
                        if (args.Length > 4) args[4] = year;
                        if (args.Length > 5) args[5] = month;
                        if (args.Length > 6) args[6] = day;
                        if (args.Length > 7) args[7] = hour;
                        if (args.Length > 8) args[8] = minute;
                        if (args.Length > 9) args[9] = second;
                        if (args.Length > 10) args[10] = workCode;

                        return result;
                    }

                default:
                    throw new NotSupportedException($"Iterator method '{methodName}' not supported for dynamic invocation");
            }
        }

        private DateTime ComposeDateTime(List<object> parts)
        {
            if (parts.Count >= 6)
            {
                try
                {
                    return new DateTime(
                        Convert.ToInt32(parts[0]),
                        Convert.ToInt32(parts[1]),
                        Convert.ToInt32(parts[2]),
                        Convert.ToInt32(parts[3]),
                        Convert.ToInt32(parts[4]),
                        Convert.ToInt32(parts[5]));
                }
                catch
                {
                    return DateTime.MinValue;
                }
            }
            return DateTime.MinValue;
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
                        return value;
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
    }
}
