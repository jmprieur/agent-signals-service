extern alias AppHost;

using KustoDeployment = AppHost::AgentSignals.AppHost.KustoDeployment;

namespace AgentSignals.Tests;

public class KustoDeploymentTests
{
    private const string External = "Data Source=https://example.kusto.windows.net;Initial Catalog=signals";

    [Fact]
    public void LocalRunsSelectExistingDatabaseOnlyWhenConfigured()
    {
        Assert.False(KustoDeployment.UseExternal(false, null, null));
        Assert.True(KustoDeployment.UseExternal(false, null, External));
    }

    [Fact]
    public void PublishingRequiresAnExplicitChoice()
    {
        Assert.Throws<InvalidOperationException>(() => KustoDeployment.UseExternal(true, null, External));
        Assert.Throws<InvalidOperationException>(() => KustoDeployment.UseExternal(true, "free", External));
    }

    [Fact]
    public void PaidAndExternalChoicesSelectTheRequestedMode()
    {
        Assert.False(KustoDeployment.UseExternal(true, "paid", null));
        Assert.True(KustoDeployment.UseExternal(true, "external", External));
        Assert.True(KustoDeployment.UseExternal(true, "external", "Data Source=https://example.kusto.windows.net/;Initial Catalog=signals"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Data Source=http://localhost;Initial Catalog=signals")]
    [InlineData("Data Source=https://example.kusto.windows.net")]
    [InlineData("Data Source=https://example.kusto.windows.net;Initial Catalog=signals;Password=secret")]
    [InlineData("Data Source=https://example.kusto.windows.net;Initial Catalog=")]
    [InlineData("Data Source=https://example.kusto.windows.net/signals;Initial Catalog=signals")]
    public void PublishingExternalRequiresAKeylessHttpsConnectionString(string? connectionString)
    {
        Assert.Throws<InvalidOperationException>(() => KustoDeployment.UseExternal(true, "external", connectionString));
    }
}
