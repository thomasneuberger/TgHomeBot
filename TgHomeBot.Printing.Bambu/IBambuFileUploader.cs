using FluentFTP;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TgHomeBot.Printing.Bambu;

public interface IBambuFileUploader
{
    /// <summary>Uploads a .gcode, .3mf or .stl file to the printer SD card via FTPS.</summary>
    Task UploadAsync(string localPath, string remotePath, CancellationToken cancellationToken = default);
}

internal class BambuFileUploader(IOptions<BambuOptions> options, ILogger<BambuFileUploader> logger) : IBambuFileUploader
{
    private const int FtpsPort = 990;

    public async Task UploadAsync(string localPath, string remotePath, CancellationToken cancellationToken = default)
    {
        var error = BambuSafety.ValidateLocalFile(localPath) ?? BambuSafety.ValidateRemotePath(remotePath);
        if (error is not null)
        {
            throw new ArgumentException(error);
        }

        var config = options.Value;
        using var client = new AsyncFtpClient(config.Host, "bblp", config.AccessCode, FtpsPort);
        client.Config.EncryptionMode = FtpEncryptionMode.Implicit;
        client.Config.ValidateAnyCertificate = true; // printers use self-signed certificates
        client.Config.DataConnectionEncryption = true;

        await client.Connect(cancellationToken);
        var status = await client.UploadFile(Path.GetFullPath(localPath), remotePath, FtpRemoteExists.Overwrite, token: cancellationToken);
        if (status == FtpStatus.Failed)
        {
            throw new IOException($"FTPS upload of {Path.GetFileName(localPath)} failed");
        }

        logger.LogInformation("Uploaded {File} to printer as {RemotePath}", Path.GetFileName(localPath), remotePath);
    }
}
