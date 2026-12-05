using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using RedShirt.Example.JobWorker.Common.Services.Utility;
using RedShirt.Example.JobWorker.Connectors.Bar.Core.Exceptions;
using RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Exceptions;

namespace RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Services.Resilience;

/// <summary>
///     Retries Bar connector operations that fail with expected transient exceptions,
///     then surfaces remaining failures as <see cref="BarException" />.
/// </summary>
internal interface IBarRetryWrapperService
{
    /// <summary>
    ///     Executes <paramref name="func" /> with retry for expected transient Bar failures.
    /// </summary>
    Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> func, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Executes <paramref name="func" /> with retry for expected transient Bar failures.
    /// </summary>
    Task RunAsync(Func<CancellationToken, Task> func, CancellationToken cancellationToken = default);
}

/// <summary>
///     Polly v8-based retry wrapper for Bar connector calls.
///     Retries when <see cref="IBarExceptionArbiterService" /> reports an expected transient failure,
///     using exponential backoff with jitter via <see cref="ISleepService" />.
///     <see cref="BarReasonToWaitException" /> instances are not retried here; they propagate to
///     <see cref="BarConnector" /> for indefinite respectful waiting.
/// </summary>
internal sealed class BarRetryWrapperService(
    IBarExceptionArbiterService exceptionArbiterService,
    ILogger<BarRetryWrapperService> logger,
    ISleepService sleepService,
    IOptions<BarRetryWrapperService.ConfigurationModel> options)
    : IBarRetryWrapperService
{
    private const int DefaultRetryCount = 3;

    private const double MaximumJitter = 0.2;

    private ResiliencePipeline? _retryPipeline;

    private ResiliencePipeline GetRetryPipeline()
    {
        return _retryPipeline ??= new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = options.Value.EffectiveRetryCount,
                ShouldHandle = args =>
                {
                    if (args.Outcome.Exception is not { } exception)
                    {
                        return PredicateResult.False();
                    }

                    if (args.Context.CancellationToken.IsCancellationRequested)
                    {
                        return PredicateResult.False();
                    }

                    if (exception is BarReasonToWaitException)
                    {
                        return PredicateResult.False();
                    }

                    var report = exceptionArbiterService.GetReport(exception);
                    return report is {IsExpected: true, CouldBeTransient: true}
                        ? PredicateResult.True()
                        : PredicateResult.False();
                },
                DelayGenerator = static _ => new ValueTask<TimeSpan?>(TimeSpan.Zero),
                OnRetry = async args =>
                {
                    var delay = GetBackoffDelay(args.AttemptNumber);
                    logger.LogWarning(args.Outcome.Exception,
                        "Retrying Bar connector operation after attempt {AttemptNumber} in {Delay}",
                        args.AttemptNumber, delay);
                    await sleepService.DelayAsync(delay, args.Context.CancellationToken);
                }
            })
            .Build();
    }

    /// <summary>
    ///     Exponential backoff (1s, 2s, 4s, etc) with up to <see cref="MaximumJitter" /> added on top.
    /// </summary>
    /// <param name="attemptNumber">Polly v8 zero-based attempt number (0 on the first retry).</param>
    private static TimeSpan GetBackoffDelay(int attemptNumber)
    {
        var backoff = TimeSpan.FromSeconds(Math.Pow(2, attemptNumber));

        // Jitter keeps callers that failed together from retrying together.
        return backoff * (1 + Random.Shared.NextDouble() * MaximumJitter);
    }

    /// <summary>
    ///     Try to get the wrapped exception.
    /// </summary>
    /// <param name="exception">Exception to be judged.</param>
    /// <param name="wrappedException">
    ///     If wrapping was appropriate, then will be <see cref="BarException" /> wrapped around the
    ///     <paramref name="exception" />.
    ///     If wrapping was not appropriate, then will be <c>null</c>.
    /// </param>
    /// <returns><c>true</c> if the exception was wrapped, else <c>false</c></returns>
    private bool TryGetWrappedException(Exception exception, out Exception? wrappedException)
    {
        wrappedException = null;

        /* Handle Special Exceptions */

        // Domain not-found is a specific connector outcome. Do not wrap as BarException.
        // ReSharper disable once ConvertIfStatementToSwitchStatement
        if (exception is BarRecordNotFoundException)
        {
            return false;
        }

        if (exception is BarReasonToWaitException)
        {
            // Special case, to not wrap. Will be handled infinitely in BarConnector.
            return false;
        }

        /* Handle General Exceptions */

        var report = exceptionArbiterService.GetReport(exception);

        if (report.AlreadyHandled && exception is BarException)
        {
            return false;
        }

        if (!report.IsExpected)
        {
            // Throw raw unexpected exception
            return false;
        }

        wrappedException = new BarException(exception)
        {
            CouldBeTransient = report.CouldBeTransient,
            IsHandled = true,
            CouldBeExternallySolvable = report.CouldBeExternallySolvable
        };
        return true;
    }

    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> func,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await GetRetryPipeline().ExecuteAsync(
                async token => await func(token),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (TryGetWrappedException(exception, out var wrappedException) && wrappedException is not null)
            {
                throw wrappedException;
            }

            // Do a flat throw to preserve stack trace
            throw;
        }
    }

    public async Task RunAsync(Func<CancellationToken, Task> func, CancellationToken cancellationToken = default)
    {
        try
        {
            await GetRetryPipeline().ExecuteAsync(
                async token => await func(token),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            if (TryGetWrappedException(exception, out var wrappedException) && wrappedException is not null)
            {
                throw wrappedException;
            }

            // Do a flat throw to preserve stack trace
            throw;
        }
    }

    internal sealed class ConfigurationModel
    {
        /// <summary>
        ///     Maximum number of retry attempts for expected transient Bar failures.
        ///     When null, <see cref="DefaultRetryCount" /> is used.
        /// </summary>
        public required int? RetryCount { get; init; }

        /// <summary>
        ///     Effective retry attempt count (floored at zero).
        /// </summary>
        public int EffectiveRetryCount => Math.Max(0, RetryCount ?? DefaultRetryCount);
    }
}