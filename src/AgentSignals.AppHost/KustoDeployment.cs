using System.Data.Common;

namespace AgentSignals.AppHost;

public static class KustoDeployment
{
    public static bool UseExternal(bool publish, string? choice, string? connectionString)
    {
        if (!publish)
        {
            return !string.IsNullOrWhiteSpace(connectionString);
        }

        if (string.Equals(choice, "paid", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(choice, "external", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Set Kusto:Deployment to 'external' for an existing cluster or 'paid' to provision a paid cluster.");
        }

        ValidateExternalConnectionString(connectionString);
        return true;
    }

    private static void ValidateExternalConnectionString(string? connectionString)
    {
        var message = "Set ConnectionStrings:signalsdb to 'Data Source=https://<cluster>;Initial Catalog=<database>' for the external cluster.";
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(message);
        }

        DbConnectionStringBuilder builder;
        try
        {
            builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException(message);
        }

        if (builder.Count != 2 ||
            !builder.TryGetValue("Data Source", out var source) ||
            !builder.TryGetValue("Initial Catalog", out var database) ||
            string.IsNullOrWhiteSpace(database as string) ||
            !Uri.TryCreate(source as string, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidOperationException(message);
        }
    }
}
