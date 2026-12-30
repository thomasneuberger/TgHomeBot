# TgHomeBot.Printing.Bambu

.NET port of the functionality of [schwarztim/bambu-mcp](https://github.com/schwarztim/bambu-mcp) as a class library for Bambu Lab printers (P1P, P1S, X1C, A1, A1 Mini). Register it with `services.AddBambu(configuration)`.

| MCP tools | .NET API |
| --- | --- |
| `mqtt_connect`, `mqtt_disconnect` | `IBambuPrinter.ConnectAsync` / `DisconnectAsync` |
| `printer_get_status`, `printer_get_cached_status`, `printer_get_version` | `RequestStatusAsync`, `GetCachedStatus`, `GetVersionAsync` |
| `printer_stop` / `pause` / `resume` | `StopPrintAsync`, `PausePrintAsync`, `ResumePrintAsync` |
| `printer_set_speed` | `SetSpeedAsync`, `SetSpeedProfileAsync` (silent/standard/sport/ludicrous) |
| `printer_send_gcode` | `SendGcodeAsync` (dangerous G-code blocked) |
| `printer_print_file`, `skip_objects` | `PrintFileAsync`, `SkipObjectsAsync` |
| `ams_change_filament`, `ams_unload_filament`, `ams_filament_mapping` | `ChangeFilamentAsync`, `UnloadFilamentAsync`, `GetAmsFilamentMapping` |
| `led_control`, `set_nozzle`, `set_temperature` | `SetLedAsync`, `SetNozzleDiameterAsync`, `SetTemperatureAsync` (limits 300C / 120C) |
| `camera_record`, `camera_timelapse` | `SetCameraRecordingAsync`, `SetTimelapseAsync` |
| `camera_snapshot` | `IBambuCamera.CaptureSnapshotAsync` |
| `ftp_upload_file` | `IBambuFileUploader.UploadAsync` (FTPS, port 990) |
| `get_user_profile`, `list_printers`, `get_printer_status` | `IBambuCloudClient` |
| `sign_message` | `IMessageSigner.Sign` |

Not ported: MakerWorld download/print, slicer, and the AI vision print monitor.

## Configuration

```json
"Bambu": {
  "Host": "192.168.1.100",
  "AccessCode": "<set externally>",
  "DeviceId": "<printer serial number>",
  "MqttPort": 8883,
  "UserId": "<optional, for signed commands>",
  "AppCertId": "<optional>",
  "AppPrivateKey": "<optional PEM, set externally>",
  "CloudBaseUrl": "https://api.bambulab.com/v1",
  "CloudAccessToken": "<optional>",
  "CloudCookies": "<optional>"
}
```

Commands are signed with RSA-SHA256 only when `AppCertId` and `AppPrivateKey` are configured (required by firmware since January 2025 unless Developer Mode is on). No certificate is bundled; supply your own. Printing `.3mf` files requires Developer Mode.
