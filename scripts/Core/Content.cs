using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArannaLike.Core;

// ---------------------------------------------------------------------------
// Content model. Files live in res://data/*.json and are authored by hand or
// by tools; the engine never hard-codes monsters/items/curves.
// ---------------------------------------------------------------------------

public sealed class GameContent
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("version")] public int Version { get; set; } = 1;
}

/// <summary>One entry of the skill/stat curve table.</summary>
public sealed class CurveEntry
{
    [JsonPropertyName("level")] public int Level { get; set; }
    [JsonPropertyName("experienceToNext")] public int ExperienceToNext { get; set; }
    [JsonPropertyName("playerHealth")] public float PlayerHealth { get; set; }
    [JsonPropertyName("playerDamageMin")] public float PlayerDamageMin { get; set; }
    [JsonPropertyName("playerDamageMax")] public float PlayerDamageMax { get; set; }
}

public sealed class MonsterDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("health")] public float Health { get; set; } = 20f;
    [JsonPropertyName("damageMin")] public float DamageMin { get; set; } = 1f;
    [JsonPropertyName("damageMax")] public float DamageMax { get; set; } = 3f;
    [JsonPropertyName("attackRange")] public float AttackRange { get; set; } = 1.8f;
    [JsonPropertyName("attackCooldown")] public float AttackCooldown { get; set; } = 1.2f;
    [JsonPropertyName("moveSpeed")] public float MoveSpeed { get; set; } = 2.5f;
    [JsonPropertyName("detectionRange")] public float DetectionRange { get; set; } = 12f;
    [JsonPropertyName("experience")] public int Experience { get; set; } = 10;
    [JsonPropertyName("color")] public float[]? Color { get; set; }
    [JsonPropertyName("scale")] public float Scale { get; set; } = 1f;
}

public sealed class ArenaDefinition
{
    [JsonPropertyName("size")] public float Size { get; set; } = 40f;
    [JsonPropertyName("wallHeight")] public float WallHeight { get; set; } = 3f;
}

public sealed class CampaignContent
{
    [JsonPropertyName("content")] public GameContent Content { get; set; } = new();
    [JsonPropertyName("arena")] public ArenaDefinition Arena { get; set; } = new();
    [JsonPropertyName("curves")] public List<CurveEntry> Curves { get; set; } = new();
    [JsonPropertyName("monsters")] public List<MonsterDefinition> Monsters { get; set; } = new();

    [JsonIgnore] private Dictionary<string, MonsterDefinition>? _monsterIndex;

    public MonsterDefinition Monster(string id)
    {
        _monsterIndex ??= BuildIndex();
        if (!_monsterIndex.TryGetValue(id, out var definition))
        {
            throw new InvalidDataException($"Unknown monster id '{id}'.");
        }
        return definition;
    }

    public CurveEntry Curve(int level)
    {
        if (Curves.Count == 0)
        {
            throw new InvalidDataException("Content has no curve entries.");
        }
        CurveEntry best = Curves[0];
        foreach (var entry in Curves)
        {
            if (entry.Level <= level && entry.Level >= best.Level)
            {
                best = entry;
            }
        }
        return best;
    }

    private Dictionary<string, MonsterDefinition> BuildIndex()
    {
        var index = new Dictionary<string, MonsterDefinition>(StringComparer.Ordinal);
        foreach (var monster in Monsters)
        {
            index[monster.Id] = monster;
        }
        return index;
    }

    public void Validate()
    {
        if (Monsters.Count == 0)
        {
            throw new InvalidDataException("Content must define at least one monster.");
        }
        if (Curves.Count == 0)
        {
            throw new InvalidDataException("Content must define at least one curve entry.");
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var monster in Monsters)
        {
            if (string.IsNullOrWhiteSpace(monster.Id))
            {
                throw new InvalidDataException("A monster entry has an empty id.");
            }
            if (!seen.Add(monster.Id))
            {
                throw new InvalidDataException($"Duplicate monster id '{monster.Id}'.");
            }
            if (monster.Health <= 0f)
            {
                throw new InvalidDataException($"Monster '{monster.Id}' has non-positive health.");
            }
            if (monster.DamageMax < monster.DamageMin)
            {
                throw new InvalidDataException($"Monster '{monster.Id}' has max damage below min damage.");
            }
        }
    }
}

public static class ContentLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static CampaignContent Parse(string json)
    {
        var content = JsonSerializer.Deserialize<CampaignContent>(json, Options)
                      ?? throw new InvalidDataException("Content file is empty.");
        content.Validate();
        return content;
    }

    public static CampaignContent Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Content file not found: {path}", path);
        }
        return Parse(File.ReadAllText(path));
    }
}
