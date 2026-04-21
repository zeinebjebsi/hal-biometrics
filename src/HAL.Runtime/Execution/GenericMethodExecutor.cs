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
    /// Generic method executor that invokes COM/Native methods based purely on JSON configuration.
    /// This is the core of the TRUE HAL - no hardcoded SDK method names.
    /// </summary>
    public class GenericMethodExecutor
    {
        private readonly dynamic _target;
        private readonly ILogger _logger;
        private readonly Dictionary<string, ITypeConverter> _converters;

        public GenericMethodExecutor(dynamic target, ILogger logger = null)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
            _logger = logger;
            _converters = new Dictionary<string, ITypeConverter>(StringComparer.OrdinalIgnoreCase)
            {
                { "DateTimeComposite", new DateTimeCompositeConverter() },
                { "Base64ToBytes", new Base64ToBytesConverter() },
                { "BytesToBase64", new BytesToBase64Converter() }
            };
        }

        /// <summary>
        /// Execute a method defined in configuration with provided parameters.
        /// </summary>
        public OperationResult<T> Execute<T>(MethodMapping method, Dictionary<string, object> inputParams = null)
        {
            try
            {
                var methodName = method.ComMethod ?? method.NativeFunction;
                if (string.IsNullOrEmpty(methodName))
                {
                    return OperationResult<T>.Fail("No method name specified in configuration");
                }

                // Build arguments from configuration
                var args = BuildArguments(method.Parameters, inputParams);
                var refParams = GetRefParameters(method.Parameters);

                // Invoke the method
                _logger?.LogDebug($"Invoking {methodName} with {args.Length} arguments");
                var result = InvokeMethod(methodName, args, method.Parameters);

                // Handle return value based on configuration
                if (method.Returns != null)
                {
                    return ExtractResult<T>(result, args, method.Returns, refParams);
                }

                // Boolean success check
                if (result is bool boolResult)
                {
                    if (boolResult)
                    {
                        return OperationResult<T>.Ok(default);
                    }
                    return OperationResult<T>.Fail("Method returned false");
                }

                return OperationResult<T>.Ok((T)result);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Method execution failed");
                return OperationResult<T>.Fail(ex);
            }
        }

        /// <summary>
        /// Execute a method that returns void/bool success.
        /// </summary>
        public OperationResult Execute(MethodMapping method, Dictionary<string, object> inputParams = null)
        {
            var result = Execute<object>(method, inputParams);
            return result.Success ? OperationResult.Ok() : OperationResult.Fail(result.ErrorMessage);
        }

        /// <summary>
        /// Execute a sequence of methods (pre-call, main, post-call pattern).
        /// </summary>
        public OperationResult ExecuteSequence(List<MethodMapping> sequence, Dictionary<string, object> inputParams = null)
        {
            foreach (var method in sequence)
            {
                var result = Execute(method, inputParams);
                if (!result.Success)
                {
                    return result;
                }
            }
            return OperationResult.Ok();
        }

        private object[] BuildArguments(List<ParameterMapping> paramDefs, Dictionary<string, object> inputParams)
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

                // Convert to target type
                value = ConvertToType(value, param.Type, param.Direction);

                // Apply input converter if specified
                if (!string.IsNullOrEmpty(param.Converter) && _converters.TryGetValue(param.Converter, out var converter))
                {
                    value = converter.ConvertTo(value);
                }

                args.Add(value);
            }

            return args.ToArray();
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

        private Dictionary<string, int> GetRefParameters(List<ParameterMapping> paramDefs)
        {
            var refParams = new Dictionary<string, int>();
            if (paramDefs == null) return refParams;

            for (int i = 0; i < paramDefs.Count; i++)
            {
                if (paramDefs[i].Direction == "Out" || paramDefs[i].Direction == "Ref")
                {
                    refParams[paramDefs[i].Name] = i;
                }
            }
            return refParams;
        }

        private object InvokeMethod(string methodName, object[] args, List<ParameterMapping> paramDefs = null)
        {
            var type = (Type)_target.GetType();

            // Create parameter modifiers - only mark Out/Ref parameters as by-ref
            ParameterModifier[] paramMods = null;
            if (args != null && args.Length > 0 && paramDefs != null)
            {
                paramMods = new ParameterModifier[1];
                paramMods[0] = new ParameterModifier(args.Length);
                for (int i = 0; i < args.Length && i < paramDefs.Count; i++)
                {
                    var dir = paramDefs[i].Direction;
                    paramMods[0][i] = dir == "Out" || dir == "Ref";
                }
            }

            try
            {
                return type.InvokeMember(
                    methodName,
                    BindingFlags.InvokeMethod,
                    null,
                    _target,
                    args,
                    paramMods,
                    null,
                    null);
            }
            catch (MissingMethodException)
            {
                // Method not found
                throw new InvalidOperationException($"Method '{methodName}' not found on target object");
            }
        }

        private OperationResult<T> ExtractResult<T>(object methodResult, object[] args, ReturnMapping returnMapping, Dictionary<string, int> refParams)
        {
            // If method returned false, it failed
            if (methodResult is bool boolResult && !boolResult)
            {
                return OperationResult<T>.Fail("Method returned false");
            }

            object value = null;

            // Extract from ref/out parameter
            if (!string.IsNullOrEmpty(returnMapping.FromParam) && refParams.TryGetValue(returnMapping.FromParam, out var paramIndex))
            {
                value = args[paramIndex];
                if (value is StringBuilder sb)
                {
                    value = sb.ToString();
                }
            }
            // Extract from multiple parameters (composite)
            else if (!string.IsNullOrEmpty(returnMapping.FromParams))
            {
                var paramNames = returnMapping.FromParams.Split(',');
                var values = new List<object>();
                foreach (var name in paramNames)
                {
                    if (refParams.TryGetValue(name.Trim(), out var idx))
                    {
                        values.Add(args[idx]);
                    }
                }
                value = values.ToArray();
            }
            else
            {
                value = methodResult;
            }

            // Apply converter
            if (!string.IsNullOrEmpty(returnMapping.Converter) && _converters.TryGetValue(returnMapping.Converter, out var converter))
            {
                value = converter.ConvertFrom(value);
            }

            // Final type conversion
            if (typeof(T) == typeof(object) || value == null)
            {
                return OperationResult<T>.Ok((T)value);
            }

            try
            {
                if (typeof(T) == typeof(DateTime) && value is object[] dateparts)
                {
                    var dt = new DateTime(
                        Convert.ToInt32(dateparts[0]),
                        Convert.ToInt32(dateparts[1]),
                        Convert.ToInt32(dateparts[2]),
                        Convert.ToInt32(dateparts[3]),
                        Convert.ToInt32(dateparts[4]),
                        Convert.ToInt32(dateparts[5]));
                    return OperationResult<T>.Ok((T)(object)dt);
                }

                return OperationResult<T>.Ok((T)Convert.ChangeType(value, typeof(T)));
            }
            catch
            {
                return OperationResult<T>.Ok((T)value);
            }
        }
    }

    #region Type Converters

    public interface ITypeConverter
    {
        object ConvertTo(object value);
        object ConvertFrom(object value);
    }

    public class DateTimeCompositeConverter : ITypeConverter
    {
        public object ConvertTo(object value)
        {
            if (value is DateTime dt)
            {
                return new object[] { dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, dt.Second };
            }
            return value;
        }

        public object ConvertFrom(object value)
        {
            if (value is object[] parts && parts.Length >= 6)
            {
                return new DateTime(
                    Convert.ToInt32(parts[0]),
                    Convert.ToInt32(parts[1]),
                    Convert.ToInt32(parts[2]),
                    Convert.ToInt32(parts[3]),
                    Convert.ToInt32(parts[4]),
                    Convert.ToInt32(parts[5]));
            }
            return value;
        }
    }

    public class Base64ToBytesConverter : ITypeConverter
    {
        public object ConvertTo(object value)
        {
            if (value is byte[] bytes)
            {
                return Convert.ToBase64String(bytes);
            }
            return value;
        }

        public object ConvertFrom(object value)
        {
            if (value is string str && !string.IsNullOrEmpty(str))
            {
                return Convert.FromBase64String(str);
            }
            return value;
        }
    }

    public class BytesToBase64Converter : ITypeConverter
    {
        public object ConvertTo(object value)
        {
            if (value is byte[] bytes)
            {
                return Convert.ToBase64String(bytes);
            }
            return value;
        }

        public object ConvertFrom(object value)
        {
            if (value is string str)
            {
                return Convert.FromBase64String(str);
            }
            return value;
        }
    }

    #endregion
}
