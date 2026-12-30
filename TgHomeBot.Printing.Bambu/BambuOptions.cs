namespace TgHomeBot.Printing.Bambu;

public class BambuOptions
{
    public string Host { get; set; } = string.Empty;
    public int MqttPort { get; set; } = 8883;
    public string MqttUsername { get; set; } = "bblp";
    public string AccessCode { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Numeric Bambu Lab user id, included in signed MQTT payloads.</summary>
    public string? UserId { get; set; }

    /// <summary>Certificate id sent in the signature header (post Jan 2025 firmware).</summary>
    public string? AppCertId { get; set; }

    /// <summary>RSA private key (PEM) used to sign MQTT commands. Commands are sent unsigned if empty.</summary>
    public string? AppPrivateKey { get; set; }

    public string CloudBaseUrl { get; set; } = "https://api.bambulab.com/v1";
    public string? CloudAccessToken { get; set; }
    public string? CloudCookies { get; set; }
}
