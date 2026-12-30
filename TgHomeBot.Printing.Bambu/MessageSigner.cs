using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace TgHomeBot.Printing.Bambu;

public interface IMessageSigner
{
    /// <summary>Signs the message with RSA-SHA256. Returns it unchanged if no private key is configured.</summary>
    JsonObject Sign(JsonObject message);
}

internal class MessageSigner(IOptions<BambuOptions> options) : IMessageSigner
{
    public JsonObject Sign(JsonObject message)
    {
        var config = options.Value;
        if (string.IsNullOrWhiteSpace(config.AppPrivateKey) || string.IsNullOrWhiteSpace(config.AppCertId))
        {
            return message;
        }

        var payload = (JsonObject)message.DeepClone();
        if (!string.IsNullOrWhiteSpace(config.UserId))
        {
            payload["user_id"] = config.UserId;
        }

        var payloadBytes = Encoding.UTF8.GetBytes(payload.ToJsonString());

        using var rsa = RSA.Create();
        rsa.ImportFromPem(config.AppPrivateKey);
        var signature = rsa.SignData(payloadBytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        payload["header"] = new JsonObject
        {
            ["sign_ver"] = "v1.0",
            ["sign_alg"] = "RSA_SHA256",
            ["sign_string"] = Convert.ToBase64String(signature),
            ["cert_id"] = config.AppCertId,
            ["payload_len"] = payloadBytes.Length
        };
        return payload;
    }
}
