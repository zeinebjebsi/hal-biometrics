using System;
using System.Collections.Generic;

namespace HAL.Kernel.Results
{
    /// <summary>
    /// Represents the result of an operation, indicating success or failure with optional error details.
    /// </summary>
    public class OperationResult
    {
        public bool Success { get; protected set; }
        public string ErrorCode { get; protected set; }
        public string ErrorMessage { get; protected set; }
        public Exception Exception { get; protected set; }
        public Dictionary<string, object> Metadata { get; protected set; } = new Dictionary<string, object>();

        protected OperationResult() { }

        public static OperationResult Ok()
        {
            return new OperationResult { Success = true };
        }

        public static OperationResult Fail(string errorMessage, string errorCode = null)
        {
            return new OperationResult
            {
                Success = false,
                ErrorMessage = errorMessage,
                ErrorCode = errorCode
            };
        }

        public static OperationResult Fail(Exception exception, string errorCode = null)
        {
            return new OperationResult
            {
                Success = false,
                ErrorMessage = exception.Message,
                ErrorCode = errorCode,
                Exception = exception
            };
        }

        public OperationResult WithMetadata(string key, object value)
        {
            Metadata[key] = value;
            return this;
        }
    }

    /// <summary>
    /// Represents the result of an operation with typed data payload.
    /// </summary>
    /// <typeparam name="T">The type of data returned on success.</typeparam>
    public class OperationResult<T> : OperationResult
    {
        public T Data { get; private set; }

        private OperationResult() { }

        public static OperationResult<T> Ok(T data)
        {
            return new OperationResult<T>
            {
                Success = true,
                Data = data
            };
        }

        public new static OperationResult<T> Fail(string errorMessage, string errorCode = null)
        {
            return new OperationResult<T>
            {
                Success = false,
                ErrorMessage = errorMessage,
                ErrorCode = errorCode
            };
        }

        public new static OperationResult<T> Fail(Exception exception, string errorCode = null)
        {
            return new OperationResult<T>
            {
                Success = false,
                ErrorMessage = exception.Message,
                ErrorCode = errorCode,
                Exception = exception
            };
        }

        public new OperationResult<T> WithMetadata(string key, object value)
        {
            Metadata[key] = value;
            return this;
        }

        public static implicit operator bool(OperationResult<T> result) => result.Success;
    }
}
