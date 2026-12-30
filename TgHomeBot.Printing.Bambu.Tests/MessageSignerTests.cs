using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace TgHomeBot.Printing.Bambu.Tests;

public class MessageSignerTests
{
    private static JsonObject Message() => new() { ["print"] = new JsonObject { ["command"] = "stop" } };

    [Test]
    public void Sign_WithoutKey_ReturnsMessageUnchanged()
    {
        var signer = new MessageSigner(Options.Create(new BambuOptions()));

        var result = signer.Sign(Message());

        Assert.That(result.ContainsKey("header"), Is.False);
    }

    [Test]
    public void Sign_WithKey_AddsVerifiableHeader()
    {
        using var rsa = RSA.Create(2048);
        var signer = new MessageSigner(Options.Create(new BambuOptions
        {
            AppPrivateKey = rsa.ExportPkcs8PrivateKeyPem(),
            AppCertId = "cert",
            UserId = "42"
        }));

        var result = signer.Sign(Message());

        var header = result["header"]!.AsObject();
        var unsigned = (JsonObject)result.DeepClone();
        unsigned.Remove("header");
        var payload = Encoding.UTF8.GetBytes(unsigned.ToJsonString());
        var signature = Convert.FromBase64String(header["sign_string"]!.GetValue<string>());

        Assert.Multiple(() =>
        {
            Assert.That(result["user_id"]!.GetValue<string>(), Is.EqualTo("42"));
            Assert.That(header["cert_id"]!.GetValue<string>(), Is.EqualTo("cert"));
            Assert.That(header["payload_len"]!.GetValue<int>(), Is.EqualTo(payload.Length));
            Assert.That(rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1), Is.True);
        });
    }
}
