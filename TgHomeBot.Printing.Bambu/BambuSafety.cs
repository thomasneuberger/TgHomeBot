using System.Text.RegularExpressions;

namespace TgHomeBot.Printing.Bambu;

public static partial class BambuSafety
{
    public const int MaxNozzleTemperature = 300;
    public const int MaxBedTemperature = 120;
    public const int MinSpeed = 1;
    public const int MaxSpeed = 166;

    private static readonly string[] BlockedGcodePrefixes =
    [
        "M112", // Emergency stop
        "M502", // Factory reset
        "M500", // Save settings to EEPROM
        "M501", // Restore settings from EEPROM
        "M997", // Firmware update
        "M999" // Restart after emergency stop
    ];

    private static readonly string[] AllowedUploadExtensions = [".gcode", ".3mf", ".stl"];

    public static IReadOnlyDictionary<string, int> SpeedProfiles { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["silent"] = 50,
        ["standard"] = 100,
        ["sport"] = 125,
        ["ludicrous"] = 166
    };

    /// <returns>An error message, or null if the G-code is allowed.</returns>
    public static string? ValidateGcode(string gcode)
    {
        var upper = gcode.Trim().ToUpperInvariant();

        foreach (var prefix in BlockedGcodePrefixes)
        {
            if (upper.StartsWith(prefix, StringComparison.Ordinal))
            {
                return $"G-code {prefix} is blocked for safety.";
            }
        }

        var nozzle = NozzleTempRegex().Match(upper);
        if (nozzle.Success && int.Parse(nozzle.Groups[1].Value) > MaxNozzleTemperature)
        {
            return $"Nozzle temperature exceeds safe limit of {MaxNozzleTemperature}C";
        }

        var bed = BedTempRegex().Match(upper);
        if (bed.Success && int.Parse(bed.Groups[1].Value) > MaxBedTemperature)
        {
            return $"Bed temperature exceeds safe limit of {MaxBedTemperature}C";
        }

        return null;
    }

    public static string? ValidateLocalFile(string localPath)
    {
        var resolved = Path.GetFullPath(localPath);
        var extension = Path.GetExtension(resolved).ToLowerInvariant();

        if (!AllowedUploadExtensions.Contains(extension))
        {
            return $"File extension \"{extension}\" not allowed. Allowed: {string.Join(", ", AllowedUploadExtensions)}";
        }

        return File.Exists(resolved) ? null : $"File not found: {resolved}";
    }

    public static string? ValidateRemotePath(string remotePath)
    {
        if (remotePath.Contains("..", StringComparison.Ordinal) || remotePath.StartsWith('/'))
        {
            return "Invalid remote path: must be a relative filename without \"..\" traversal";
        }

        return null;
    }

    [GeneratedRegex(@"^M10[49]\s+S(\d{1,9})")]
    private static partial Regex NozzleTempRegex();

    [GeneratedRegex(@"^M140\s+S(\d{1,9})")]
    private static partial Regex BedTempRegex();
}
