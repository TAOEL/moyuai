using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Moyu.Platform.Sdk;

var baseUrl = Environment.GetEnvironmentVariable("MOYU_BASE_URL") ?? "http://127.0.0.1:3000";
var email = Environment.GetEnvironmentVariable("MOYU_EMAIL")
    ?? throw new InvalidOperationException("MOYU_EMAIL is required");
var password = Environment.GetEnvironmentVariable("MOYU_PASSWORD")
    ?? throw new InvalidOperationException("MOYU_PASSWORD is required");
var productId = Environment.GetEnvironmentVariable("MOYU_PRODUCT_ID") ?? "prod_moyu";
var host = Environment.GetEnvironmentVariable("MOYU_HOST") ?? "cdr";
var keepDevice = Environment.GetEnvironmentVariable("MOYU_KEEP_DEVICE") == "1";

using var rsa = RSA.Create(2048);
using var client = new MoyuClient(new MoyuClientOptions
{
    BaseAddress = new Uri(baseUrl),
    Timeout = TimeSpan.FromSeconds(20),
    MaxRetries = 2,
});

string Sign(string canonical) =>
    Convert.ToBase64String(rsa.SignData(
        Encoding.UTF8.GetBytes(canonical),
        HashAlgorithmName.SHA256,
        RSASignaturePadding.Pkcs1));

var login = await client.Auth.LoginAsync(email, password);
Console.WriteLine($"PASS login user={login.User.UserId} correlation={login.CorrelationId}");

var installId = $"sdk-int-{DateTime.UtcNow:yyyyMMddHHmmss}-{RandomNumberGenerator.GetHexString(6)}";
var registered = await client.Devices.RegisterAsync(new DeviceRegisterRequest
{
    InstallId = installId,
    DeviceName = "SDK Integration Runner",
    Platform = "windows",
    Host = host,
    AppVersion = "1.0.0",
    KeyAlgorithm = "RS256",
    PublicKey = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()),
});
var deviceId = registered.Device.DeviceId;
Console.WriteLine($"PASS device.register device={deviceId} correlation={registered.CorrelationId}");

try
{
    var ensure = await client.Licenses.EnsureAsync(productId, deviceId, Sign);
    Console.WriteLine(
        $"PASS license.ensure activation={ensure.License.ActivationId} status={ensure.License.Status} " +
        $"modules={ensure.License.Modules.Count} correlation={ensure.CorrelationId}");

    var me = await client.Auth.GetMeAsync();
    Console.WriteLine($"PASS me user={me.User.UserId} emailVerified={me.User.EmailVerified}");

    var status = await client.Licenses.GetStatusAsync(productId, deviceId);
    Console.WriteLine($"PASS license.status status={status.License.Status} correlation={status.CorrelationId}");

    var refreshed = await client.Licenses.RefreshAsync(
        productId,
        deviceId,
        ensure.License.LicenseToken,
        Sign);
    Console.WriteLine(
        $"PASS license.refresh activation={refreshed.License.ActivationId} status={refreshed.License.Status} " +
        $"correlation={refreshed.CorrelationId}");

    var entitlements = await client.Entitlements.ListAsync(productId, deviceId);
    Console.WriteLine(
        $"PASS entitlements items={entitlements.Items.Count} modules={entitlements.Modules.Count} " +
        $"correlation={entitlements.CorrelationId}");

    var catalog = await client.Catalog.GetAsync(productId, host);
    Console.WriteLine(
        $"PASS catalog host={catalog.Host} modules={catalog.Modules.Count} " +
        $"executable={catalog.Modules.Count(module => module.CanExecute)}");

    var plans = await client.Commerce.GetPlansAsync();
    Console.WriteLine($"PASS commerce.plans plans={plans.Plans.Count}");

    var orders = await client.Commerce.ListOrdersAsync();
    Console.WriteLine($"PASS commerce.orders orders={orders.Count}");
}
finally
{
    if (!keepDevice)
    {
        try
        {
            await client.Devices.UnbindAsync(deviceId);
            Console.WriteLine("PASS device.unbind cleanup=true");
        }
        catch (Exception error)
        {
            Console.WriteLine($"WARN device.unbind cleanup failed: {error.Message}");
        }
    }
}
