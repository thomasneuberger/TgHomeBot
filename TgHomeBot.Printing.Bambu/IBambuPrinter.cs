using System.Text.Json.Nodes;

namespace TgHomeBot.Printing.Bambu;

public record PrintFileOptions
{
    public required string File { get; init; }
    public int Plate { get; init; } = 1;
    public IReadOnlyList<int>? AmsMapping { get; init; }
    public string BedType { get; init; } = "auto";
    public bool BedLeveling { get; init; } = true;
    public bool FlowCalibration { get; init; } = true;
    public bool VibrationCalibration { get; init; } = true;
    public bool LayerInspect { get; init; }
    public bool Timelapse { get; init; }
    public bool UseAms { get; init; } = true;
    public string? SubtaskName { get; init; }
}

public record CachedPrinterStatus(JsonObject Status, DateTimeOffset? CachedAt)
{
    public int? AgeSeconds => CachedAt is null ? null : (int)Math.Round((DateTimeOffset.UtcNow - CachedAt.Value).TotalSeconds);
}

public record AmsTray(
    int Unit,
    int Slot,
    int GlobalSlot,
    string FilamentType,
    string? ColorHex,
    int? RemainingPercent,
    string? SubBrand);

public record AmsFilamentMapping(string? CurrentTray, IReadOnlyList<AmsTray> Trays);

public enum Heater
{
    Nozzle,
    Bed
}

/// <summary>Local control of a Bambu Lab printer over MQTT.</summary>
public interface IBambuPrinter
{
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);

    Task<CachedPrinterStatus> RequestStatusAsync(CancellationToken cancellationToken = default);
    CachedPrinterStatus GetCachedStatus();
    Task<JsonObject> GetVersionAsync(CancellationToken cancellationToken = default);

    Task<JsonObject> StopPrintAsync(CancellationToken cancellationToken = default);
    Task<JsonObject> PausePrintAsync(CancellationToken cancellationToken = default);
    Task<JsonObject> ResumePrintAsync(CancellationToken cancellationToken = default);
    Task<JsonObject> SetSpeedAsync(int percent, CancellationToken cancellationToken = default);
    Task<JsonObject> SetSpeedProfileAsync(string profile, CancellationToken cancellationToken = default);
    Task<JsonObject> SendGcodeAsync(string gcode, CancellationToken cancellationToken = default);
    Task<JsonObject> PrintFileAsync(PrintFileOptions options, CancellationToken cancellationToken = default);
    Task<JsonObject> SkipObjectsAsync(IReadOnlyCollection<int> objectIds, CancellationToken cancellationToken = default);

    Task<JsonObject> ChangeFilamentAsync(int tray, int? targetTemperature = null, CancellationToken cancellationToken = default);
    Task<JsonObject> UnloadFilamentAsync(CancellationToken cancellationToken = default);
    AmsFilamentMapping? GetAmsFilamentMapping();

    Task<JsonObject> SetLedAsync(bool on, string node = "chamber_light", CancellationToken cancellationToken = default);
    Task<JsonObject> SetNozzleDiameterAsync(double diameter, CancellationToken cancellationToken = default);
    Task<JsonObject> SetTemperatureAsync(Heater heater, int temperature, CancellationToken cancellationToken = default);

    Task<JsonObject> SetCameraRecordingAsync(bool enabled, CancellationToken cancellationToken = default);
    Task<JsonObject> SetTimelapseAsync(bool enabled, CancellationToken cancellationToken = default);
}
