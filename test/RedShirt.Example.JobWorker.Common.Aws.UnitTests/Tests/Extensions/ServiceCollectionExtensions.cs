using Amazon.SimpleSystemsManagement;
using Microsoft.Extensions.DependencyInjection;
using RedShirt.Example.JobWorker.Common.Aws.Extensions;

namespace RedShirt.Example.JobWorker.Common.Aws.UnitTests.Tests.Extensions;

public class ServiceCollectionExtensions
{
    [Fact]
    public void Test_Configure_NoServiceUrl()
    {
        var environment = new Dictionary<string, string>
        {
            ["AWS_SERVICE_URL"] = string.Empty,
            ["AWS_ACCESS_KEY_ID"] = "foo",
            ["AWS_SECRET_ACCESS_KEY"] = "bar",
            ["AWS_SESSION_TOKEN"] = "foobar"
        };

        TestUtilities.WrapEnvironment(environment, () =>
        {
            var provider = new ServiceCollection()
                .AddAwsServiceWithLocalSupport<IAmazonSimpleSystemsManagement>()
                .BuildServiceProvider();
            Assert.NotNull(provider);
        });
    }

    [Fact]
    public void Test_Configure_WithServiceUrl()
    {
        var environment = new Dictionary<string, string>
        {
            ["AWS_SERVICE_URL"] = "http://1234",
            ["AWS_ACCESS_KEY_ID"] = "foo",
            ["AWS_SECRET_ACCESS_KEY"] = "bar",
            ["AWS_SESSION_TOKEN"] = "foobar"
        };

        TestUtilities.WrapEnvironment(environment, () =>
        {
            var provider = new ServiceCollection()
                .AddAwsServiceWithLocalSupport<IAmazonSimpleSystemsManagement>()
                .BuildServiceProvider();
            Assert.NotNull(provider);
        });
    }

    [Fact]
    public void Test_Configure_WithServiceUrl_SignsForConfiguredRegion()
    {
        var environment = new Dictionary<string, string>
        {
            ["AWS_SERVICE_URL"] = "http://localhost:4566",
            ["AWS_REGION"] = "ca-central-1",
            ["AWS_ACCESS_KEY_ID"] = "foo",
            ["AWS_SECRET_ACCESS_KEY"] = "bar",
            ["AWS_SESSION_TOKEN"] = "foobar"
        };

        TestUtilities.WrapEnvironment(environment, () =>
        {
            var client = new ServiceCollection()
                .AddAwsServiceWithLocalSupport<IAmazonSimpleSystemsManagement>()
                .BuildServiceProvider()
                .GetRequiredService<IAmazonSimpleSystemsManagement>();

            Assert.Equal("http://localhost:4566", client.Config.ServiceURL.TrimEnd('/'));
            Assert.Equal("ca-central-1", client.Config.AuthenticationRegion);
        });
    }
}
