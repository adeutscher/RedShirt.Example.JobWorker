namespace RedShirt.Example.JobWorker.Connectors.Bar.Implementation.Exceptions;

/// <summary>
///     Bar is assumed to be unavailable for the time being (for example after auth or token
///     recovery failed within the refresh cooldown window, or an HTTP 503 with a <c>Retry-After</c> header).
/// </summary>
internal sealed class BarTemporarilyUnavailableException : BarReasonToWaitException
{
    public BarTemporarilyUnavailableException(TimeSpan? retryAfter = null)
        : base("Bar is assumed to be unavailable for the time being.")
    {
        RetryAfter = retryAfter;
        IsHandled = false;
        CouldBeTransient = false;
        CouldBeExternallySolvable = true;
    }
}