using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;

namespace TgHomeBot.Printing.Bambu;

internal sealed class BambuPrinter(IOptions<BambuOptions> options, IMessageSigner signer, ILogger<BambuPrinter> logger)
    : IBambuPrinter, IAsyncDisposable
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StatusPushDelay = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonObject>> _pending = new();
    private readonly object _statusLock = new();
    private IMqttClient? _client;
    private JsonObject _status = new();
    private DateTimeOffset? _statusTime;
    private int _sequenceId;

    private BambuOptions Options => options.Value;
    private string ReportTopic => $"device/{Options.DeviceId}/report";
    private string RequestTopic => $"device/{Options.DeviceId}/request";

    public bool IsConnected => _client?.IsConnected ?? false;

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(Options.Host) || string.IsNullOrWhiteSpace(Options.AccessCode) || string.IsNullOrWhiteSpace(Options.DeviceId))
        {
            throw new InvalidOperationException("Bambu Host, AccessCode and DeviceId must be configured.");
        }

        await DisconnectAsync(cancellationToken);

        var client = new MqttClientFactory().CreateMqttClient();
        client.ApplicationMessageReceivedAsync += OnMessageReceived;

        var clientOptions = new MqttClientOptionsBuilder()
            .WithTcpServer(Options.Host, Options.MqttPort)
            .WithCredentials(Options.MqttUsername, Options.AccessCode)
            .WithTlsOptions(tls => tls.UseTls().WithCertificateValidationHandler(_ => true)) // printers use self-signed certificates
            .WithTimeout(TimeSpan.FromSeconds(10))
            .Build();

        try
        {
            await client.ConnectAsync(clientOptions, cancellationToken);
            await client.SubscribeAsync(ReportTopic, MqttQualityOfServiceLevel.AtMostOnce, cancellationToken);
        }
        catch (Exception ex)
        {
            client.Dispose();
            throw new InvalidOperationException(
                $"Could not connect to printer: {ex.Message}. Bambu printers allow only one MQTT client at a time - close BambuStudio, OrcaSlicer or Home Assistant and retry.",
                ex);
        }

        _client = client;
        logger.LogInformation("Connected to Bambu printer at {Host}:{Port}", Options.Host, Options.MqttPort);
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        var client = Interlocked.Exchange(ref _client, null);
        if (client is null)
        {
            return;
        }

        try
        {
            if (client.IsConnected)
            {
                await client.DisconnectAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            client.ApplicationMessageReceivedAsync -= OnMessageReceived;
            client.Dispose();
            lock (_statusLock)
            {
                _status = new JsonObject();
                _statusTime = null;
            }
        }
    }

    public async ValueTask DisposeAsync() => await DisconnectAsync();

    public async Task<CachedPrinterStatus> RequestStatusAsync(CancellationToken cancellationToken = default)
    {
        // Printers may lag when pushall is requested more often than every 5 minutes.
        await SendCommandAsync("pushing", "pushall", waitForResponse: false, cancellationToken: cancellationToken);
        await Task.Delay(StatusPushDelay, cancellationToken);
        return GetCachedStatus();
    }

    public CachedPrinterStatus GetCachedStatus()
    {
        lock (_statusLock)
        {
            return new CachedPrinterStatus((JsonObject)_status.DeepClone(), _statusTime);
        }
    }

    public Task<JsonObject> GetVersionAsync(CancellationToken cancellationToken = default) =>
        SendCommandAsync("info", "get_version", cancellationToken: cancellationToken);

    public Task<JsonObject> StopPrintAsync(CancellationToken cancellationToken = default) =>
        SendCommandAsync("print", "stop", cancellationToken: cancellationToken);

    public Task<JsonObject> PausePrintAsync(CancellationToken cancellationToken = default) =>
        SendCommandAsync("print", "pause", cancellationToken: cancellationToken);

    public Task<JsonObject> ResumePrintAsync(CancellationToken cancellationToken = default) =>
        SendCommandAsync("print", "resume", cancellationToken: cancellationToken);

    public Task<JsonObject> SetSpeedAsync(int percent, CancellationToken cancellationToken = default)
    {
        if (percent is < BambuSafety.MinSpeed or > BambuSafety.MaxSpeed)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), $"Speed must be between {BambuSafety.MinSpeed} and {BambuSafety.MaxSpeed}");
        }

        return SendCommandAsync("print", "print_speed", new JsonObject { ["param"] = percent.ToString(CultureInfo.InvariantCulture) }, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> SetSpeedProfileAsync(string profile, CancellationToken cancellationToken = default)
    {
        if (!BambuSafety.SpeedProfiles.TryGetValue(profile, out var speed))
        {
            throw new ArgumentException($"Unknown speed profile. Use: {string.Join(", ", BambuSafety.SpeedProfiles.Keys)}", nameof(profile));
        }

        return SetSpeedAsync(speed, cancellationToken);
    }

    public Task<JsonObject> SendGcodeAsync(string gcode, CancellationToken cancellationToken = default)
    {
        var error = BambuSafety.ValidateGcode(gcode);
        if (error is not null)
        {
            throw new InvalidOperationException(error);
        }

        return SendCommandAsync("print", "gcode_line", new JsonObject { ["param"] = gcode }, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> PrintFileAsync(PrintFileOptions options, CancellationToken cancellationToken = default)
    {
        var error = BambuSafety.ValidateRemotePath(options.File);
        if (error is not null)
        {
            throw new ArgumentException(error, nameof(options));
        }

        var common = new JsonObject
        {
            ["bed_type"] = options.BedType,
            ["flow_cali"] = options.FlowCalibration,
            ["vibration_cali"] = options.VibrationCalibration,
            ["layer_inspect"] = options.LayerInspect,
            ["timelapse"] = options.Timelapse,
            ["use_ams"] = options.UseAms
        };

        if (options.File.EndsWith(".3mf", StringComparison.OrdinalIgnoreCase))
        {
            // Requires Developer Mode on the printer.
            common["param"] = $"Metadata/plate_{options.Plate}.gcode";
            common["file"] = options.File;
            common["url"] = $"file:///sdcard/{options.File}";
            common["subtask_name"] = options.SubtaskName ?? options.File[..^".3mf".Length];
            common["project_id"] = "0";
            common["profile_id"] = "0";
            common["task_id"] = "0";
            common["subtask_id"] = "0";
            common["bed_leveling"] = options.BedLeveling;
            common["ams_mapping"] = new JsonArray((options.AmsMapping ?? [0]).Select(i => JsonValue.Create(i)).ToArray<JsonNode?>());
            return SendCommandAsync("print", "project_file", common, cancellationToken: cancellationToken);
        }

        common["param"] = options.File;
        common["subtask_name"] = options.File;
        common["bed_levelling"] = options.BedLeveling;
        return SendCommandAsync("print", "gcode_file", common, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> SkipObjectsAsync(IReadOnlyCollection<int> objectIds, CancellationToken cancellationToken = default)
    {
        if (objectIds.Count == 0)
        {
            throw new ArgumentException("Provide at least one object ID to skip", nameof(objectIds));
        }

        return SendCommandAsync("print", "skip_objects", new JsonObject
        {
            ["obj_list"] = new JsonArray(objectIds.Select(i => JsonValue.Create(i)).ToArray<JsonNode?>())
        }, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> ChangeFilamentAsync(int tray, int? targetTemperature = null, CancellationToken cancellationToken = default)
    {
        if (tray is < 0 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(tray), "AMS tray must be between 0 and 3");
        }

        var parameters = new JsonObject { ["target"] = tray };
        if (targetTemperature is not null)
        {
            parameters["curr_temp"] = targetTemperature;
        }

        return SendCommandAsync("print", "ams_change_filament", parameters, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> UnloadFilamentAsync(CancellationToken cancellationToken = default) =>
        SendCommandAsync("print", "unload_filament", cancellationToken: cancellationToken);

    public AmsFilamentMapping? GetAmsFilamentMapping()
    {
        var status = GetCachedStatus().Status;
        if (status["ams"] is not JsonObject ams || ams["ams"] is not JsonArray units || units.Count == 0)
        {
            return null;
        }

        var trays = new List<AmsTray>();
        foreach (var unit in units.OfType<JsonObject>())
        {
            if (!int.TryParse(unit["id"]?.ToString(), out var unitId))
            {
                continue;
            }

            foreach (var tray in (unit["tray"] as JsonArray)?.OfType<JsonObject>() ?? [])
            {
                if (!int.TryParse(tray["id"]?.ToString(), out var slot))
                {
                    continue;
                }

                var type = tray["tray_type"]?.ToString();
                trays.Add(new AmsTray(
                    unitId,
                    slot,
                    unitId * 4 + slot,
                    string.IsNullOrEmpty(type) ? "empty" : type,
                    tray["tray_color"]?.ToString(),
                    int.TryParse(tray["remain"]?.ToString(), out var remain) ? remain : null,
                    tray["tray_sub_brands"]?.ToString()));
            }
        }

        return new AmsFilamentMapping(ams["tray_now"]?.ToString(), trays);
    }

    public Task<JsonObject> SetLedAsync(bool on, string node = "chamber_light", CancellationToken cancellationToken = default)
    {
        if (node is not ("chamber_light" or "work_light"))
        {
            throw new ArgumentException("LED node must be chamber_light or work_light", nameof(node));
        }

        return SendCommandAsync("system", "ledctrl", new JsonObject
        {
            ["led_node"] = node,
            ["led_mode"] = on ? "on" : "off"
        }, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> SetNozzleDiameterAsync(double diameter, CancellationToken cancellationToken = default)
    {
        if (diameter <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(diameter), "Nozzle diameter must be positive");
        }

        return SendCommandAsync("print", "set_accessories", new JsonObject
        {
            ["accessory_type"] = "nozzle",
            ["nozzle_diameter"] = diameter.ToString(CultureInfo.InvariantCulture)
        }, cancellationToken: cancellationToken);
    }

    public Task<JsonObject> SetTemperatureAsync(Heater heater, int temperature, CancellationToken cancellationToken = default)
    {
        var limit = heater == Heater.Nozzle ? BambuSafety.MaxNozzleTemperature : BambuSafety.MaxBedTemperature;
        if (temperature < 0 || temperature > limit)
        {
            throw new ArgumentOutOfRangeException(nameof(temperature), $"{heater} temperature must be between 0 and {limit}C");
        }

        var gcode = heater == Heater.Nozzle ? $"M104 S{temperature}" : $"M140 S{temperature}";
        return SendGcodeAsync(gcode, cancellationToken);
    }

    public Task<JsonObject> SetCameraRecordingAsync(bool enabled, CancellationToken cancellationToken = default) =>
        SendCommandAsync("camera", "ipcam_record_set", new JsonObject { ["control"] = enabled ? "enable" : "disable" }, cancellationToken: cancellationToken);

    public Task<JsonObject> SetTimelapseAsync(bool enabled, CancellationToken cancellationToken = default) =>
        SendCommandAsync("camera", "ipcam_timelapse", new JsonObject { ["control"] = enabled ? "enable" : "disable" }, cancellationToken: cancellationToken);

    private async Task<JsonObject> SendCommandAsync(
        string type,
        string command,
        JsonObject? parameters = null,
        bool waitForResponse = true,
        CancellationToken cancellationToken = default)
    {
        var client = _client;
        if (client is null || !client.IsConnected)
        {
            throw new InvalidOperationException("Printer is not connected. Call ConnectAsync first.");
        }

        var sequenceId = Interlocked.Increment(ref _sequenceId).ToString(CultureInfo.InvariantCulture);
        var body = new JsonObject
        {
            ["sequence_id"] = sequenceId,
            ["command"] = command
        };
        foreach (var (name, value) in parameters ?? [])
        {
            body[name] = value?.DeepClone();
        }

        var message = signer.Sign(new JsonObject { [type] = body });
        var publish = new MqttApplicationMessageBuilder()
            .WithTopic(RequestTopic)
            .WithPayload(message.ToJsonString())
            .Build();

        if (!waitForResponse)
        {
            await client.PublishAsync(publish, cancellationToken);
            return new JsonObject { ["sent"] = true, ["command"] = $"{type}.{command}" };
        }

        var key = ResponseKey(type, sequenceId);
        var completion = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[key] = completion;
        try
        {
            await client.PublishAsync(publish, cancellationToken);
            return await completion.Task.WaitAsync(CommandTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"Command '{type}.{command}' timed out after {CommandTimeout.TotalSeconds:0}s");
        }
        finally
        {
            _pending.TryRemove(key, out _);
        }
    }

    private static string ResponseKey(string type, string sequenceId) => $"{type}:{sequenceId}";

    private Task OnMessageReceived(MqttApplicationMessageReceivedEventArgs args)
    {
        try
        {
            if (JsonNode.Parse(args.ApplicationMessage.ConvertPayloadToString()) is not JsonObject data)
            {
                return Task.CompletedTask;
            }

            if ((data["print"] ?? data["mc_print"]) is JsonObject status)
            {
                lock (_statusLock)
                {
                    foreach (var (key, value) in status)
                    {
                        _status[key] = value?.DeepClone();
                    }

                    _statusTime = DateTimeOffset.UtcNow;
                }
            }

            foreach (var (type, value) in data)
            {
                if (value is JsonObject body
                    && body["sequence_id"]?.ToString() is { } sequenceId
                    && _pending.TryGetValue(ResponseKey(type, sequenceId), out var completion))
                {
                    completion.TrySetResult(body);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Ignoring unparsable MQTT message");
        }

        return Task.CompletedTask;
    }
}
