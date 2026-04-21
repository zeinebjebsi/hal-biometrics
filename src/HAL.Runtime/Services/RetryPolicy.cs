using System;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using HAL.Abstractions;
using HAL.Core.Results;
using Microsoft.Extensions.Logging;

namespace HAL.Runtime.Services
{
    /// <summary>
    /// Retry policy with exponential backoff for device operations.
    /// </summary>
    public class RetryPolicy : IRetryPolicy
    {
        private readonly ILogger _logger;

        public int MaxRetries { get; }
        public TimeSpan BaseDelay { get; }
        public TimeSpan MaxDelay { get; }

        public event EventHandler<RetryEventArgs> OnRetry;

        public RetryPolicy(int maxRetries = 3, TimeSpan? baseDelay = null, TimeSpan? maxDelay = null, ILogger logger = null)
        {
            MaxRetries = maxRetries;
            BaseDelay = baseDelay ?? TimeSpan.FromSeconds(1);
            MaxDelay = maxDelay ?? TimeSpan.FromSeconds(30);
            _logger = logger;
        }

        public async Task<OperationResult<T>> ExecuteAsync<T>(
            Func<CancellationToken, Task<OperationResult<T>>> operation,
            CancellationToken ct = default)
        {
            Exception lastException = null;
            string lastError = null;

            for (int attempt = 1; attempt <= MaxRetries + 1; attempt++)
            {
                try
                {
                    ct.ThrowIfCancellationRequested();

                    var result = await operation(ct);

                    if (result.Success)
                    {
                        return result;
                    }

                    if (!ShouldRetry(result, attempt))
                    {
                        return result;
                    }

                    lastError = result.ErrorMessage;

                    if (attempt <= MaxRetries)
                    {
                        var delay = GetDelay(attempt);
                        RaiseRetryEvent(attempt, null, lastError, delay);
                        await Task.Delay(delay, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastException = ex;

                    if (!ShouldRetry(ex, attempt))
                    {
                        return OperationResult<T>.Fail(ex);
                    }

                    if (attempt <= MaxRetries)
                    {
                        var delay = GetDelay(attempt);
                        RaiseRetryEvent(attempt, ex, ex.Message, delay);
                        await Task.Delay(delay, ct);
                    }
                }
            }

            if (lastException != null)
            {
                return OperationResult<T>.Fail(lastException);
            }

            return OperationResult<T>.Fail($"Operation failed after {MaxRetries + 1} attempts: {lastError}");
        }

        public async Task<OperationResult> ExecuteAsync(
            Func<CancellationToken, Task<OperationResult>> operation,
            CancellationToken ct = default)
        {
            Exception lastException = null;
            string lastError = null;

            for (int attempt = 1; attempt <= MaxRetries + 1; attempt++)
            {
                try
                {
                    ct.ThrowIfCancellationRequested();

                    var result = await operation(ct);

                    if (result.Success)
                    {
                        return result;
                    }

                    if (!ShouldRetry(result, attempt))
                    {
                        return result;
                    }

                    lastError = result.ErrorMessage;

                    if (attempt <= MaxRetries)
                    {
                        var delay = GetDelay(attempt);
                        RaiseRetryEvent(attempt, null, lastError, delay);
                        await Task.Delay(delay, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    lastException = ex;

                    if (!ShouldRetry(ex, attempt))
                    {
                        return OperationResult.Fail(ex);
                    }

                    if (attempt <= MaxRetries)
                    {
                        var delay = GetDelay(attempt);
                        RaiseRetryEvent(attempt, ex, ex.Message, delay);
                        await Task.Delay(delay, ct);
                    }
                }
            }

            if (lastException != null)
            {
                return OperationResult.Fail(lastException);
            }

            return OperationResult.Fail($"Operation failed after {MaxRetries + 1} attempts: {lastError}");
        }

        public bool ShouldRetry(Exception exception, int attemptNumber)
        {
            if (attemptNumber > MaxRetries)
                return false;

            // Retry on transient network errors
            if (exception is SocketException)
                return true;

            if (exception is TimeoutException)
                return true;

            if (exception is System.IO.IOException)
                return true;

            // Check inner exception
            if (exception.InnerException != null)
                return ShouldRetry(exception.InnerException, attemptNumber);

            return false;
        }

        public bool ShouldRetry(OperationResult result, int attemptNumber)
        {
            if (attemptNumber > MaxRetries)
                return false;

            if (result.Success)
                return false;

            var error = result.ErrorMessage?.ToLowerInvariant() ?? "";

            // Retry on connection errors
            if (error.Contains("connection") || error.Contains("timeout") ||
                error.Contains("network") || error.Contains("socket"))
            {
                return true;
            }

            return false;
        }

        public TimeSpan GetDelay(int attemptNumber)
        {
            // Exponential backoff with jitter
            var exponentialDelay = TimeSpan.FromTicks(BaseDelay.Ticks * (long)Math.Pow(2, attemptNumber - 1));

            if (exponentialDelay > MaxDelay)
            {
                exponentialDelay = MaxDelay;
            }

            // Add jitter (0-25% of delay)
            var jitter = TimeSpan.FromTicks((long)(exponentialDelay.Ticks * new Random().NextDouble() * 0.25));

            return exponentialDelay + jitter;
        }

        private void RaiseRetryEvent(int attempt, Exception ex, string errorMessage, TimeSpan nextDelay)
        {
            _logger?.LogWarning("Retry attempt {Attempt}/{MaxRetries} after error: {Error}. Waiting {Delay}ms",
                attempt, MaxRetries, errorMessage, nextDelay.TotalMilliseconds);

            OnRetry?.Invoke(this, new RetryEventArgs(attempt, ex, errorMessage, nextDelay));
        }
    }

    /// <summary>
    /// Builder for creating retry policies.
    /// </summary>
    public class RetryPolicyBuilder
    {
        private int _maxRetries = 3;
        private TimeSpan _baseDelay = TimeSpan.FromSeconds(1);
        private TimeSpan _maxDelay = TimeSpan.FromSeconds(30);
        private ILogger _logger;

        public RetryPolicyBuilder WithMaxRetries(int maxRetries)
        {
            _maxRetries = maxRetries;
            return this;
        }

        public RetryPolicyBuilder WithBaseDelay(TimeSpan baseDelay)
        {
            _baseDelay = baseDelay;
            return this;
        }

        public RetryPolicyBuilder WithMaxDelay(TimeSpan maxDelay)
        {
            _maxDelay = maxDelay;
            return this;
        }

        public RetryPolicyBuilder WithLogger(ILogger logger)
        {
            _logger = logger;
            return this;
        }

        public RetryPolicy Build()
        {
            return new RetryPolicy(_maxRetries, _baseDelay, _maxDelay, _logger);
        }

        /// <summary>
        /// Create a default retry policy.
        /// </summary>
        public static RetryPolicy Default => new RetryPolicy();

        /// <summary>
        /// Create an aggressive retry policy for critical operations.
        /// </summary>
        public static RetryPolicy Aggressive => new RetryPolicy(5, TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(15));

        /// <summary>
        /// Create a patient retry policy for non-urgent operations.
        /// </summary>
        public static RetryPolicy Patient => new RetryPolicy(3, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1));

        /// <summary>
        /// Create a no-retry policy.
        /// </summary>
        public static RetryPolicy NoRetry => new RetryPolicy(0);
    }
}
