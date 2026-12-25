// SPDX-License-Identifier: MIT
// SPDX-FileCopyrightText: 2026 WS-CatGirl（路边一只萝莉控芙芙）

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace MagLoadProgression;

/// <summary>
/// User editable settings (mod root: config.jsonc; legacy fallback: config.json).
/// </summary>
public sealed class ModConfig
{
    public const double DefaultLoadTimeSpeedProgress = 1.5d;

    [JsonPropertyName("enabled")] public bool Enabled { get; set; } = true;
    [JsonPropertyName("loadTimeSpeedProgress")] public double LoadTimeSpeedProgress { get; set; } = DefaultLoadTimeSpeedProgress;
    [JsonPropertyName("guardEnabled")] public bool GuardEnabled { get; set; } = false;
    [JsonPropertyName("writeReport")] public bool WriteReport { get; set; } = true;
}

/// <summary>
/// Strict, per-field config parser. Unknown keys and invalid values never partially apply:
/// the affected setting falls back to its documented default and a warning is recorded.
/// </summary>
internal static class ModConfigParser
{
    internal const double MinProgress = 0d;
    internal const double MaxProgress = 60d;

    internal static ModConfig Parse(string json, out List<string> warnings)
    {
        var config = new ModConfig();
        warnings = [];

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
        }
        catch (JsonException ex)
        {
            warnings.Add($"configuration is not valid JSON ({ex.Message}); all settings fall back to defaults");
            return config;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                warnings.Add("configuration root must be a JSON object; all settings fall back to defaults");
                return config;
            }

            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name.ToLowerInvariant())
                {
                    case "enabled":
                        config.Enabled = ReadBool(property, "enabled", config.Enabled, warnings);
                        break;
                    case "loadtimespeedprogress":
                        config.LoadTimeSpeedProgress = ReadProgress(property, warnings);
                        break;
                    case "guardenabled":
                        config.GuardEnabled = ReadBool(property, "guardEnabled", config.GuardEnabled, warnings);
                        break;
                    case "writereport":
                        config.WriteReport = ReadBool(property, "writeReport", config.WriteReport, warnings);
                        break;
                    default:
                        warnings.Add($"unknown config key '{property.Name}' was ignored");
                        break;
                }
            }
        }

        return config;
    }

    private static bool ReadBool(JsonProperty property, string name, bool fallback, List<string> warnings)
    {
        if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return property.Value.GetBoolean();
        }

        warnings.Add($"{name} must be true or false; using default {fallback.ToString().ToLowerInvariant()}");
        return fallback;
    }

    private static double ReadProgress(JsonProperty property, List<string> warnings)
    {
        if (property.Value.ValueKind == JsonValueKind.Number
            && property.Value.TryGetDouble(out var value)
            && double.IsFinite(value)
            && value >= MinProgress
            && value <= MaxProgress)
        {
            // Normalise negative zero so logs/reports always read "0".
            return value == 0d ? 0d : value;
        }

        warnings.Add(
            "loadTimeSpeedProgress must be a finite number in [0, 60]; using default "
            + ModConfig.DefaultLoadTimeSpeedProgress.ToString("R", CultureInfo.InvariantCulture));
        return ModConfig.DefaultLoadTimeSpeedProgress;
    }
}

/// <summary>
/// Server-side "Mag Drills elite load progression" tuner.
///
/// Server contract rechecked against SPT 5.0.0 / EFT 1.3.5.1.48982:
///   - GlobalTable.Configuration.LoadTimeSpeedProgress is a public finite double with a setter.
///   - SPT serialises GlobalTable.Configuration to clients as the globals config node.
///
/// Client formula verified against SPT 4.1.6 / EFT 0.16.9.5 (Mono client). EFT 1.3.5.1 uses IL2CPP,
/// so these client-side details still need runtime verification on SPT 5.0.0:
///   - EFT.Player+PlayerInventoryController+LoadMagazineProcess applies the field only when
///     MagDrillsLoadProgression (elite) is true:
///       _cooldown = Mathf.Clamp(_cooldown - _loadOneAmmoSpeed * p / 100f, _loadOneAmmoSpeed * 40f / 100f, 10f)
///     The first round starts at _loadOneAmmoSpeed; each loaded round lowers the next cooldown by p%.
///     Unloading passes elite=false and ignores the field.
///
/// This mod changes only the in-memory LoadTimeSpeedProgress field. It never edits globals.json or
/// any other globals field. No client plugin is required or shipped.
/// </summary>
[Injectable(InjectionType.Singleton, OnLoadOrder.PostLoad)]
public class MagLoadProgressionMod : IOnLoad, IOnUpdate
{
    private const double GuardLogIntervalSeconds = 60d;
    private const string FieldName = "GlobalTable.Configuration.LoadTimeSpeedProgress";

    private readonly GlobalTable _globalTable;
    private readonly ISptLogger<MagLoadProgressionMod> _logger;
    private readonly string _modDir;
    private readonly List<string> _configWarnings = [];

    private ModConfig _config;
    private double _target;
    private int _guardReapplyCount;
    private int _guardSuppressedLogs;
    private DateTimeOffset _lastDriftLogUtc = DateTimeOffset.MinValue;
    private DateTimeOffset _lastGuardErrorUtc = DateTimeOffset.MinValue;

    public MagLoadProgressionMod(GlobalTable globalTable, ISptLogger<MagLoadProgressionMod> logger)
    {
        _globalTable = globalTable;
        _logger = logger;
        _modDir = Path.GetDirectoryName(typeof(MagLoadProgressionMod).Assembly.Location) ?? AppContext.BaseDirectory;
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        _config = LoadConfig(out var warnings);
        _configWarnings.Clear();
        _configWarnings.AddRange(warnings);
        foreach (var warning in warnings)
        {
            _logger.Warning($"[MagLoadProgression] config: {warning}", null);
        }

        _guardReapplyCount = 0;
        _guardSuppressedLogs = 0;
        _lastDriftLogUtc = DateTimeOffset.MinValue;
        _lastGuardErrorUtc = DateTimeOffset.MinValue;

        if (!_config.Enabled)
        {
            var currentText = TryReadCurrent(out var current, out var readError)
                ? FormatNumber(current)
                : $"unreadable ({readError})";
            _logger.Info(
                $"[MagLoadProgression] disabled by config (enabled=false); {FieldName} left unchanged at {currentText}.",
                null);
            return Task.CompletedTask;
        }

        _target = _config.LoadTimeSpeedProgress;
        if (!TryReadCurrent(out var before, out var readFailure))
        {
            _logger.Error($"[MagLoadProgression] cannot read {FieldName}; nothing changed: {readFailure}", null);
            WriteReport("failed", null, null, readFailure);
            return Task.CompletedTask;
        }

        double? after = null;
        string status;
        string error = null;

        try
        {
            var configuration = _globalTable.Configuration;
            configuration.LoadTimeSpeedProgress = _target;
            after = configuration.LoadTimeSpeedProgress;
            if (after.Value == _target)
            {
                status = before == _target ? "unchanged" : "applied";
            }
            else
            {
                status = "mismatch";
                error = "readback differs from requested value after assignment";
            }
        }
        catch (Exception ex)
        {
            status = "failed";
            error = $"{ex.GetType().Name}: {ex.Message}";
            if (TryReadCurrent(out var currentAfter, out _))
            {
                after = currentAfter;
            }
        }

        if (status == "failed")
        {
            _logger.Error(
                $"[MagLoadProgression] failed to set {FieldName}: original={FormatNumber(before)}, requested={FormatNumber(_target)}; {error}",
                null);
            WriteReport(status, before, after, error);
            return Task.CompletedTask;
        }

        if (status == "mismatch")
        {
            _logger.Warning(
                $"[MagLoadProgression] {FieldName} was set but readback differs: original={FormatNumber(before)}, requested={FormatNumber(_target)}, readback={FormatNumber(after.Value)}; another mod or a setter hook may have overwritten it. guardEnabled={_config.GuardEnabled.ToString().ToLowerInvariant()}.",
                null);
        }
        else
        {
            _logger.Info(
                $"[MagLoadProgression] {FieldName} original={FormatNumber(before)} -> new={FormatNumber(after.Value)} ({status}); {DescribeProgress(_target)}; guardEnabled={_config.GuardEnabled.ToString().ToLowerInvariant()}. Restart the server and start a new raid to load this value.",
                null);
        }

        WriteReport(status, before, after, error);
        _logger.Info(
            "[MagLoadProgression] Coexistence: mods that only change other globals fields (for example BaseLoadTime or BaseUnloadTime) do not overwrite LoadTimeSpeedProgress; a mod that writes LoadTimeSpeedProgress after this mod can override it (last writer wins). With guardEnabled=true, later drift is re-applied on an update tick; inspect this log, report.json and search other mods for LoadTimeSpeedProgress.",
            null);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Optional, default-off runtime guard. It re-applies the requested value when another mod later
    /// changes the field. Repeated drift warnings are throttled to one per 60 seconds to avoid log spam.
    /// This is self-healing, not a lock: a competing mod can still overwrite the field again.
    /// </summary>
    public Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        if (_config is null || !_config.Enabled || !_config.GuardEnabled)
        {
            return Task.FromResult(true);
        }

        try
        {
            var configuration = _globalTable.Configuration;
            if (configuration is null)
            {
                LogGuardErrorThrottled("GlobalTable.Configuration is null");
                return Task.FromResult(true);
            }

            var current = configuration.LoadTimeSpeedProgress;
            if (current == _target)
            {
                return Task.FromResult(true);
            }

            var now = DateTimeOffset.UtcNow;
            var shouldLog = _lastDriftLogUtc == DateTimeOffset.MinValue
                            || (now - _lastDriftLogUtc).TotalSeconds >= GuardLogIntervalSeconds;

            if (!shouldLog)
            {
                configuration.LoadTimeSpeedProgress = _target;
                _guardReapplyCount++;
                _guardSuppressedLogs++;
                return Task.FromResult(true);
            }

            var suppressed = _guardSuppressedLogs;
            configuration.LoadTimeSpeedProgress = _target;
            _guardReapplyCount++;
            _guardSuppressedLogs = 0;
            _lastDriftLogUtc = now;
            var readback = configuration.LoadTimeSpeedProgress;

            var message =
                $"[MagLoadProgression] guard: {FieldName} drift detected (current={FormatNumber(current)}, expected={FormatNumber(_target)}); re-applied requested value (readback={FormatNumber(readback)}, reapplies={_guardReapplyCount})";
            if (suppressed > 0)
            {
                message += $"; {suppressed} similar drift log(s) were suppressed";
            }
            message += ".";

            if (readback == _target)
            {
                _logger.Warning(message, null);
            }
            else
            {
                _logger.Error(
                    message + " Readback still differs; another mod may be rewriting the field continuously.",
                    null);
            }
        }
        catch (Exception ex)
        {
            LogGuardErrorThrottled($"{ex.GetType().Name}: {ex.Message}");
        }

        return Task.FromResult(true);
    }

    /// <summary>
    /// Human-readable tier summary used in the startup log.
    /// </summary>
    internal static string DescribeProgress(double progress)
    {
        if (progress == 0d)
        {
            return "per-round decrement 0% (progressive speed-up off: cooldown stays at the first-round value; 40% floor not reached)";
        }

        var rawDecrements = 60d / progress;
        if (!double.IsFinite(rawDecrements))
        {
            return $"per-round decrement {FormatNumber(progress)}% of the first-round single-shot cooldown; the 40% client floor needs more decrements than can be represented; elite Mag Drills only; applies to all magazines and characters";
        }

        var decrements = Math.Ceiling(rawDecrements - 1e-9d);
        var nextRound = decrements + 1d;
        var decrementWord = decrements == 1d ? "decrement" : "decrements";
        return $"per-round decrement {FormatNumber(progress)}% of the first-round single-shot cooldown; 40% client floor after about {FormatNumber(decrements)} {decrementWord} (from about round {FormatNumber(nextRound)}, then it stops decreasing); elite Mag Drills only; applies to all magazines and characters";
    }

    private static string FormatNumber(double value)
    {
        return value == 0d ? "0" : value.ToString("R", CultureInfo.InvariantCulture);
    }

    private bool TryReadCurrent(out double value, out string error)
    {
        value = 0d;
        error = null;
        try
        {
            var configuration = _globalTable.Configuration;
            if (configuration is null)
            {
                error = "GlobalTable.Configuration is null";
                return false;
            }

            value = configuration.LoadTimeSpeedProgress;
            if (!double.IsFinite(value))
            {
                error = "current LoadTimeSpeedProgress is not finite";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    private void LogGuardErrorThrottled(string message)
    {
        var now = DateTimeOffset.UtcNow;
        if (_lastGuardErrorUtc != DateTimeOffset.MinValue
            && (now - _lastGuardErrorUtc).TotalSeconds < GuardLogIntervalSeconds)
        {
            return;
        }

        _lastGuardErrorUtc = now;
        _logger.Warning(
            $"[MagLoadProgression] guard: could not verify or re-apply {FieldName}: {message}",
            null);
    }

    private ModConfig LoadConfig(out List<string> warnings)
    {
        warnings = [];
        var jsoncPath = Path.Combine(_modDir, "config.jsonc");
        var legacyPath = Path.Combine(_modDir, "config.json");

        string path;
        if (File.Exists(jsoncPath))
        {
            path = jsoncPath;
            if (File.Exists(legacyPath))
            {
                warnings.Add("both config.jsonc and config.json exist; using config.jsonc and ignoring config.json");
            }
        }
        else if (File.Exists(legacyPath))
        {
            path = legacyPath;
        }
        else
        {
            warnings.Add($"neither config.jsonc nor config.json was found in '{_modDir}'; using defaults");
            return new ModConfig();
        }

        var fileName = Path.GetFileName(path);
        try
        {
            var text = File.ReadAllText(path);
            var config = ModConfigParser.Parse(text, out var parseWarnings);
            warnings.AddRange(parseWarnings);
            return config;
        }
        catch (Exception ex)
        {
            warnings.Add($"could not read {fileName} ({ex.GetType().Name}: {ex.Message}); using defaults");
            return new ModConfig();
        }
    }

    private void WriteReport(string status, double? before, double? after, string error)
    {
        if (_config is null || !_config.WriteReport)
        {
            return;
        }

        try
        {
            var report = new
            {
                generatedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                mod = "MagLoadProgression",
                field = FieldName,
                config = new
                {
                    enabled = _config.Enabled,
                    loadTimeSpeedProgress = _config.LoadTimeSpeedProgress,
                    guardEnabled = _config.GuardEnabled,
                    writeReport = _config.WriteReport
                },
                configWarnings = _configWarnings.ToList(),
                before,
                after,
                changed = before.HasValue && after.HasValue && before.Value != after.Value,
                status,
                error
            };

            var path = Path.Combine(_modDir, "report.json");
            var json = JsonSerializer.Serialize(report, ReportJsonOptions);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            _logger.Warning($"[MagLoadProgression] could not write report.json: {ex.Message}", null);
        }
    }

    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

/// <summary>
/// SPT 4.1.6 and 5.0.0 load metadata from the single IModMetadata implementation in the assembly
/// and validate ModGuid/Name/Author/License/SptVersion.
/// </summary>
public class MagLoadProgressionMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.work.magloadprogression";
    public string Name { get; init; } = "Mag Load Progression";
    public string Author { get; init; } = "WS-CatGirl（路边一只萝莉控芙芙） <whitesocks_crs@outlook.com>";
    public List<string> Contributors { get; init; } = [];
    public SemanticVersioning.Version Version { get; init; } = SemanticVersioning.Version.Parse("0.3.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }
    public List<string> Incompatibilities { get; init; } = [];
    public Dictionary<string, SemanticVersioning.Range> ModDependencies { get; init; } = [];
    public string Url { get; init; } = "https://github.com/WS-CatGirl/SPT-MagLoadProgression";
    public string License { get; init; } = "MIT";
}
