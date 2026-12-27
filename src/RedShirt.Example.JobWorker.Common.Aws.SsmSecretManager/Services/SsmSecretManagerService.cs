using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using RedShirt.Example.JobWorker.Common.Aws.SsmSecretManager.Services.Resilience;
using RedShirt.Example.JobWorker.Common.SecretManagers.Core.Exceptions;
using RedShirt.Example.JobWorker.Common.SecretManagers.Core.Services;
using System.Text.RegularExpressions;

namespace RedShirt.Example.JobWorker.Common.Aws.SsmSecretManager.Services;

internal sealed partial class SsmSecretManagerService(
    IAmazonSimpleSystemsManagement ssm,
    ISsmRetryWrapperService retryWrapperService) : ISecretManagerService
{
    /// <summary>
    ///     AWS GetParameters allows at most 10 names per request.
    /// </summary>
    private const int MaxNamesPerRequest = 10;

    /// <summary>
    ///     Regular expression for AWS Systems Manager Parameter Store hierarchical paths.
    ///     Paths must start with /, use only a-zA-Z0-9_.- in each segment, contain at most 15
    ///     hierarchy levels, and be at most 2048 characters.
    ///     Source: https://docs.aws.amazon.com/systems-manager/latest/userguide/sysman-paramstore-su-create.html
    /// </summary>
    [GeneratedRegex(@"^(?=.{1,2048}\z)(/[a-zA-Z0-9_.-]+){1,15}\z")]
    private static partial Regex HierarchicalNameRegex();

    /// <summary>
    ///     Regular expression for non-hierarchical parameter names, such as <c>MyParameter</c>. These use the same
    ///     characters as a path segment and are at most 2048 characters.
    ///     Source: https://docs.aws.amazon.com/systems-manager/latest/userguide/sysman-paramstore-su-create.html
    /// </summary>
    [GeneratedRegex(@"^[a-zA-Z0-9_.-]{1,2048}\z")]
    private static partial Regex PlainNameRegex();

    /// <summary>
    ///     Regular expression for parameter ARNs, such as
    ///     <c>arn:aws:ssm:us-east-1:123456789012:parameter/shared/value</c>, which are needed to read a parameter shared
    ///     from another account. The part after <c>parameter/</c> is the parameter name without its leading slash, and
    ///     must obey the same rules as a hierarchical path.
    ///     Source: https://docs.aws.amazon.com/systems-manager/latest/userguide/parameter-store-shared-parameters.html
    /// </summary>
    [GeneratedRegex(@"^arn:aws[a-zA-Z-]*:ssm:[a-z0-9-]+:\d{12}:parameter/(?<name>.+)\z")]
    private static partial Regex ParameterArnRegex();

    /// <summary>
    ///     Checks a key against the parameter name forms that AWS accepts: a hierarchical path (<c>/a/b</c>), a
    ///     non-hierarchical name (<c>MyParameter</c>), or a parameter ARN.
    /// </summary>
    private static bool IsValidKey(string key)
    {
        if (HierarchicalNameRegex().IsMatch(key) || PlainNameRegex().IsMatch(key))
        {
            return true;
        }

        var arn = ParameterArnRegex().Match(key);
        return arn.Success && HierarchicalNameRegex().IsMatch("/" + arn.Groups["name"].Value);
    }

    private static void ThrowIfInvalidKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || !IsValidKey(key))
        {
            throw new WorkerSecretManagerException($"Invalid secret path: {key}")
                {CouldBeTransient = false, IsHandled = false, CouldBeExternallySolvable = false};
        }
    }

    public async Task<string> GetSecretAsync(string key, CancellationToken cancellationToken = default)
    {
        ThrowIfInvalidKey(key);

        var response = await retryWrapperService.RunAsync(ct =>
            ssm.GetParameterAsync(new GetParameterRequest
            {
                Name = key,
                WithDecryption = true
            }, ct), cancellationToken);

        return response.Parameter.Value;
    }

    public async Task<Dictionary<string, string>> GetSecretsAsync(List<string> keys,
        CancellationToken cancellationToken = default)
    {
        foreach (var key in keys)
        {
            ThrowIfInvalidKey(key);
        }

        var result = new Dictionary<string, string>();
        var remaining = keys.Distinct().ToList();

        while (remaining.Count > 0)
        {
            var batch = remaining.Take(MaxNamesPerRequest).ToList();
            remaining = remaining.Skip(MaxNamesPerRequest).ToList();

            var response = await retryWrapperService.RunAsync(ct =>
                ssm.GetParametersAsync(new GetParametersRequest
                {
                    Names = batch,
                    WithDecryption = true
                }, ct), cancellationToken);

            foreach (var parameter in response.Parameters)
            {
                result[parameter.Name] = parameter.Value;
            }
        }

        return result;
    }
}