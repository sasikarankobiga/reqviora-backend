using Npgsql;

namespace Reqviora.Api.Configuration;

public static class SimulatedBillingConfiguration
{
    public static void Validate(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!configuration.GetValue<bool>("Billing:SimulatedCheckoutEnabled"))
            return;

        var connection = new NpgsqlConnectionStringBuilder(
            configuration.GetConnectionString("ReqvioraDatabase") ?? "");
        if (!environment.IsDevelopment() ||
            configuration.GetValue<bool>("Billing:Enabled") ||
            configuration.GetValue<bool>("Billing:RefundsEnabled") ||
            configuration.GetValue<bool>("Billing:CheckoutEnabled") ||
            configuration.GetValue<bool>("Billing:PayHere:NotificationsEnabled") ||
            !configuration.GetValue("Billing:Sandbox", true) ||
            (connection.Host is not ("127.0.0.1" or "localhost")) ||
            (connection.Database is not ("reqviora_isolated_smoke" or "reqviora_isolated_demo")) ||
            configuration["AccountLinks:BaseUrl"]?.TrimEnd('/') != "http://127.0.0.1:3011")
        {
            throw new InvalidOperationException(
                "Simulated checkout requires the isolated development database and frontend with PayHere disabled.");
        }
    }
}
