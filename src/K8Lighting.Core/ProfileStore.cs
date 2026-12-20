// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Text.Json;
using System.Text.Json.Serialization;

namespace K8Lighting.Core;

public sealed class AppSettings
{
    public string ActiveProfile { get; set; } = "classic";
    public bool StartMinimized { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool TrayHintShown { get; set; }

    /// <summary>Turn the lighting off while the screen is off. A locked session alone keeps it on.</summary>
    public bool BlankOnDisplayOff { get; set; } = true;

    /// <summary>Turn the lighting off while the PC goes to sleep.</summary>
    public bool BlankOnSleep { get; set; } = true;

    /// <summary>The single switch of 0.4.x; read once to carry an "off" choice over, never written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? BlankWhenIdle { get; set; }

    /// <summary>Interface language: "en" or "ru"; null until chosen (see <see cref="ProfileStore.HasSettings"/>).</summary>
    public string? UiLanguage { get; set; }

    /// <summary>Interface languages: code and native name. English is the default.</summary>
    public static IReadOnlyList<(string Code, string Name)> UiLanguages { get; } = [("en", "English"), ("ru", "Русский")];

    /// <summary>Show every setting, not only the main ones.</summary>
    public bool AdvancedMode { get; set; }

    /// <summary>Language switches closer together than this only fade, without the effect.</summary>
    public int QuickSwitchMs { get; set; } = 300;

    /// <summary>Profiles shown while a program is in the foreground.</summary>
    public List<AppRule> AppRules { get; set; } = [];

    /// <summary>The profile id for a program file name such as "game.exe", or null.</summary>
    public string? ProfileFor(string? exe) =>
        exe is null ? null : AppRules?.FirstOrDefault(r => string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase))?.ProfileId;
}

/// <summary>Show <see cref="ProfileId"/> while <see cref="Exe"/> (file name only) is in the foreground.</summary>
public sealed class AppRule
{
    public string Exe { get; set; } = "";
    public string ProfileId { get; set; } = "";
}

/// <summary>Profiles and settings as JSON files in one folder on this computer.</summary>
public sealed class ProfileStore(string folder)
{
    public const long MaxFileBytes = 256 * 1024;

    public string Folder { get; } = folder;
    private string ProfilesFolder => Path.Combine(Folder, "profiles");
    private string SettingsPath => Path.Combine(Folder, "settings.json");
    private string HintsPath => Path.Combine(Folder, "hints.json");

    /// <summary>Whether settings were saved before, i.e. this is not a first start.</summary>
    public bool HasSettings => File.Exists(SettingsPath);

    /// <summary>Shortcut hints; the built-in sets when the file is missing or unreadable.</summary>
    public HintOptions LoadHints(Action<string>? warn = null)
    {
        try
        {
            if (File.Exists(HintsPath))
            {
                if (new FileInfo(HintsPath).Length > MaxFileBytes) throw new InvalidDataException("hints.json is too large");
                HintOptions hints = JsonSerializer.Deserialize<HintOptions>(File.ReadAllBytes(HintsPath), Json) ?? new();
                hints.Normalize();
                return hints;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        {
            warn?.Invoke($"hints.json: {e.Message}");
        }
        var fresh = new HintOptions();
        fresh.Normalize();
        return fresh;
    }

    public void SaveHints(HintOptions hints) => WriteAtomic(HintsPath, JsonSerializer.SerializeToUtf8Bytes(hints, Json));

    public static JsonSerializerOptions Json { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DictionaryKeyPolicy = null,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new RgbConverter());
        return options;
    }

    public List<Profile> LoadProfiles(Action<string>? warn = null)
    {
        var result = new List<Profile>();
        if (Directory.Exists(ProfilesFolder))
        {
            foreach (string file in Directory.EnumerateFiles(ProfilesFolder, "*.json").Order(StringComparer.Ordinal))
            {
                try
                {
                    Profile profile = ReadProfile(file);
                    if (result.Any(p => p.Id == profile.Id)) profile.Id = Guid.NewGuid().ToString("N");
                    result.Add(profile);
                }
                catch (Exception e) when (e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
                {
                    warn?.Invoke($"{Path.GetFileName(file)}: {e.Message}");
                }
            }
        }
        if (result.Count == 0) result.AddRange(Profile.BuiltIns());
        return result;
    }

    public static Profile ReadProfile(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > MaxFileBytes) throw new InvalidDataException("Profile file is too large.");
        Profile profile = JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(path), Json)
            ?? throw new InvalidDataException("Empty profile.");
        profile.Normalize();
        return profile;
    }

    public void SaveProfile(Profile profile)
    {
        profile.Normalize();
        WriteAtomic(Path.Combine(ProfilesFolder, profile.Id + ".json"), JsonSerializer.SerializeToUtf8Bytes(profile, Json));
    }

    public void DeleteProfile(Profile profile)
    {
        string path = Path.Combine(ProfilesFolder, profile.Id + ".json");
        if (File.Exists(path)) File.Delete(path);
    }

    public static void Export(Profile profile, string path) =>
        WriteAtomic(path, JsonSerializer.SerializeToUtf8Bytes(profile, Json));

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath) && new FileInfo(SettingsPath).Length <= MaxFileBytes)
            {
                AppSettings settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(SettingsPath), Json) ?? new();
                settings.AppRules = (settings.AppRules ?? [])
                    .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Exe) && !string.IsNullOrWhiteSpace(r.ProfileId))
                    .Select(r => new AppRule { Exe = FileName(r.Exe.Trim()), ProfileId = r.ProfileId })
                    .Where(r => r.Exe.Length is > 0 and <= 260).ToList();
                if (settings.BlankWhenIdle == false) settings.BlankOnDisplayOff = settings.BlankOnSleep = false;
                settings.BlankWhenIdle = null;
                settings.QuickSwitchMs = Math.Clamp(settings.QuickSwitchMs, 0, 2000);
                if (!AppSettings.UiLanguages.Any(l => l.Code == settings.UiLanguage)) settings.UiLanguage = null;
                return settings;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new();
    }

    /// <summary>The file name of a Windows or POSIX path.</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    public void SaveSettings(AppSettings settings) =>
        WriteAtomic(SettingsPath, JsonSerializer.SerializeToUtf8Bytes(settings, Json));

    private static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    private sealed class RgbConverter : JsonConverter<Rgb>
    {
        public override Rgb Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Rgb.TryParse(reader.GetString(), out Rgb c) ? c : throw new JsonException("Colour must be #RRGGBB.");

        public override void Write(Utf8JsonWriter writer, Rgb value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToHex());

        public override Rgb ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Read(ref reader, typeToConvert, options);

        public override void WriteAsPropertyName(Utf8JsonWriter writer, Rgb value, JsonSerializerOptions options) =>
            writer.WritePropertyName(value.ToHex());
    }
}
