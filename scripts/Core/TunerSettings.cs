using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArannaLike.Core;

/// <summary>Placement of one weapon family in the hand (relative to the hand bone).</summary>
public sealed class WeaponPlacement
{
    /// <summary>Length of the weapon after scaling (metres).</summary>
    [JsonPropertyName("length")] public float Length { get; set; } = 1.35f;

    /// <summary>Rotation around the hand's X axis (degrees).</summary>
    [JsonPropertyName("rotX")] public float RotX { get; set; } = 90f;
    [JsonPropertyName("rotY")] public float RotY { get; set; }
    [JsonPropertyName("rotZ")] public float RotZ { get; set; }

    /// <summary>Grip point along the weapon model (fraction from its lower bound).</summary>
    [JsonPropertyName("grip")] public float Grip { get; set; } = 0.18f;

    /// <summary>Extra offset in the hand's local space (metres).</summary>
    [JsonPropertyName("offsetX")] public float OffsetX { get; set; }
    [JsonPropertyName("offsetY")] public float OffsetY { get; set; }
    [JsonPropertyName("offsetZ")] public float OffsetZ { get; set; }
}

/// <summary>
/// Settings of the standalone animation tuner (data/tuner.json). The game reads the same
/// file at startup: the weapon placements below are applied to every hero weapon.
/// </summary>
public sealed class TunerSettings
{
    [JsonPropertyName("staff")] public WeaponPlacement Staff { get; set; } = new() { Length = 1.33f, Grip = 0.18f };
    [JsonPropertyName("bow")] public WeaponPlacement Bow { get; set; } = new() { Length = 1.45f, Grip = 0.55f };
    [JsonPropertyName("blade")] public WeaponPlacement Blade { get; set; } = new() { Length = 1.35f, Grip = 0.18f };

    /// <summary>How long the attack pose is held (seconds) — also the hero's attack lockout.</summary>
    [JsonPropertyName("attackLockout")] public float AttackLockout { get; set; } = 0.45f;

    /// <summary>Tuner test scenario: enemy the attacks are tried against.</summary>
    [JsonPropertyName("enemy")] public TunerEnemy Enemy { get; set; } = new();

    public sealed class TunerEnemy
    {
        [JsonPropertyName("monster")] public string Monster { get; set; } = "mire_crawler";
        [JsonPropertyName("distance")] public float Distance { get; set; } = 2f;
        [JsonPropertyName("angle")] public float Angle { get; set; }
    }

    /// <summary>Weapon family used for a weapon model key ("Staff", "Bow_Wooden", "Claymore"…).</summary>
    public WeaponPlacement For(string weaponKey)
    {
        if (weaponKey.Contains("Staff", StringComparison.Ordinal))
        {
            return Staff;
        }
        return weaponKey.StartsWith("Bow", StringComparison.Ordinal) ? Bow : Blade;
    }
}

public static class TunerSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Settings used by the game (loaded from data/tuner.json when present).</summary>
    public static TunerSettings Current { get; set; } = new();

    public static string DefaultPath => "data/tuner.json";

    public static bool Reload(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                Current = new TunerSettings();
                return false;
            }
            Current = JsonSerializer.Deserialize<TunerSettings>(File.ReadAllText(path), Options) ?? new TunerSettings();
            return true;
        }
        catch (Exception)
        {
            Current = new TunerSettings();
            return false;
        }
    }

    public static void Save(TunerSettings settings, string path)
    {
        Current = settings;
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
    }
}
