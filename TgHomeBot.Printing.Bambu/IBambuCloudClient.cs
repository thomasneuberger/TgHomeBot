using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace TgHomeBot.Printing.Bambu;

/// <summary>Bambu Lab cloud API access (requires an access token or session cookies).</summary>
public interface IBambuCloudClient
{
    Task<JsonNode?> GetUserProfileAsync(CancellationToken cancellationToken = default);
    Task<JsonNode?> ListPrintersAsync(CancellationToken cancellationToken = default);
    Task<JsonNode?> GetPrinterStatusAsync(string deviceId, CancellationToken cancellationToken = default);
}

internal class BambuCloudClient(HttpClient httpClient, IOptions<BambuOptions> options) : IBambuCloudClient
{
    public Task<JsonNode?> GetUserProfileAsync(CancellationToken cancellationToken = default) =>
        GetAsync("/user-service/my/profile", cancellationToken);

    public Task<JsonNode?> ListPrintersAsync(CancellationToken cancellationToken = default) =>
        GetAsync("/user-service/my/devices", cancellationToken);

    public Task<JsonNode?> GetPrinterStatusAsync(string deviceId, CancellationToken cancellationToken = default) =>
        GetAsync($"/device-service/devices/{Uri.EscapeDataString(deviceId)}/status", cancellationToken);

    private async Task<JsonNode?> GetAsync(string endpoint, CancellationToken cancellationToken)
    {
        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.CloudAccessToken) && string.IsNullOrWhiteSpace(config.CloudCookies))
        {
            throw new InvalidOperationException("Cloud API requires authentication. Configure Bambu:CloudAccessToken or Bambu:CloudCookies.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, config.CloudBaseUrl.TrimEnd('/') + endpoint);
        request.Headers.Add("x-bbl-client-type", "web");
        request.Headers.Add("x-bbl-client-name", "Portal");
        request.Headers.Add("x-bbl-client-version", "00.00.00.01");

        if (!string.IsNullOrWhiteSpace(config.CloudAccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.CloudAccessToken);
        }
        else
        {
            request.Headers.Add("Cookie", config.CloudCookies);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
    }
}
