using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Results;

namespace HAL.Abstractions
{
    /// <summary>
    /// Defines a retry policy for handling transient failures in device operations.
    /// </summary>
    public interface IRetryPolicy
    {
        /// <summary>
        /// Maximum number of retry attempts.
        /// </summary>
        int MaxRetries { get; }

        /// <summary>
        /// Base delay between retries.
        /// </summary>
        TimeSpan BaseDelay { get; }

        /// <summary>
        /// Maximum delay between retries (for exponential backoff).
        /// </summary>
        TimeSpan MaxDelay { get; }

        /// <summary>
        /// Execute an operation with retry logic.
        /// </summary>
        Task<OperationResult<T>> ExecuteAsync<T>(
            Func<CancellationToken, Task<OperationResult<T>>> operation,
            CancellationToken ct = default);

        /// <summary>
        /// Execute an operation with retry logic.
        /// </summary>
        Task<OperationResult> ExecuteAsync(
            Func<CancellationToken, Task<OperationResult>> operation,
            CancellationToken ct = default);

        /// <summary>
        /// Determines if an exception should trigger a retry.
        /// </summary>
        bool ShouldRetry(Exception exception, int attemptNumber);

        /// <summary>
        /// Determines if a failed result should trigger a retry.
        /// </summary>
        bool ShouldRetry(OperationResult result, int attemptNumber);

        /// <summary>
        /// Calculates the delay before the next retry attempt.
        /// </summary>
        TimeSpan GetDelay(int attemptNumber);
    }

    /// <summary>
    /// Event args for retry events.
    /// </summary>
    public class RetryEventArgs : EventArgs
    {
        public int AttemptNumber { get; }
        public Exception Exception { get; }
        public string ErrorMessage { get; }
        public TimeSpan NextDelay { get; }

        public RetryEventArgs(int attemptNumber, Exception exception, string errorMessage, TimeSpan nextDelay)
        {
            AttemptNumber = attemptNumber;
            Exception = exception;
            ErrorMessage = errorMessage;
            NextDelay = nextDelay;
        }
    }
}
