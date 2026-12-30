using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;

namespace TgHomeBot.Printing.Bambu;

public interface IBambuCamera
{
    /// <summary>Captures a single JPEG frame from the chamber camera.</summary>
    Task<byte[]> CaptureSnapshotAsync(CancellationToken cancellationToken = default);
}

internal class BambuCamera(IOptions<BambuOptions> options) : IBambuCamera
{
    private const int CameraPort = 6000;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<byte[]> CaptureSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var config = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        var token = timeout.Token;

        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(config.Host, CameraPort, token);
            await using var tls = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true); // self-signed certificate
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = config.Host }, token);

            var auth = new byte[80];
            BitConverter.GetBytes(0x40).CopyTo(auth, 0);
            BitConverter.GetBytes(0x3000).CopyTo(auth, 4);
            Encoding.ASCII.GetBytes(config.MqttUsername).CopyTo(auth, 16);
            Encoding.ASCII.GetBytes(config.AccessCode).CopyTo(auth, 48);
            await tls.WriteAsync(auth, token);

            var header = new byte[16];
            while (true)
            {
                await tls.ReadExactlyAsync(header, token);
                var size = header[0] | (header[1] << 8) | (header[2] << 16);
                var frame = new byte[size];
                await tls.ReadExactlyAsync(frame, token);

                if (size > 4 && frame[0] == 0xFF && frame[1] == 0xD8 && frame[^2] == 0xFF && frame[^1] == 0xD9)
                {
                    return frame;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Camera snapshot timed out");
        }
    }
}
