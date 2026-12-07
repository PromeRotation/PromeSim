using System.Text.Json.Serialization;

namespace PromeSim.Core.Data;

/// <summary>
/// 离线从 FFXIV 客户端 sqpack 提取的版本化静态游戏数据快照。
/// 与 Lumina 解耦，供仿真内核与版本对比工具直接使用。
/// </summary>
public sealed class GameDataSnapshot
{
    public string SchemaVersion { get; set; } = "1.0";
    public string GameBuildVersion { get; set; } = "unknown";
    public string Language { get; set; } = "ChineseSimplified";
    public DateTimeOffset ExtractedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public Dictionary<uint, ActionRecord> Actions { get; set; } = new();
    public Dictionary<uint, StatusRecord> Statuses { get; set; } = new();
    public Dictionary<uint, TraitRecord> Traits { get; set; } = new();
    public Dictionary<uint, ParamGrowRecord> ParamGrows { get; set; } = new();
}

public sealed class ActionRecord
{
    public uint Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public byte ClassJobId { get; set; }
    public byte ClassJobLevel { get; set; }
    public byte ActionCategoryId { get; set; }
    public ushort Cast100ms { get; set; }
    public ushort Recast100ms { get; set; }
    public byte CooldownGroup { get; set; }
    public byte AdditionalCooldownGroup { get; set; }
    public byte MaxCharges { get; set; }
    public sbyte Range { get; set; }
    public byte EffectRange { get; set; }
    public byte CastType { get; set; }
    public byte XAxisModifier { get; set; }
    public uint ActionComboId { get; set; }
    public uint UnlockLinkId { get; set; }
    public bool IsPlayerAction { get; set; }
    public bool IsPvP { get; set; }
    public string Description { get; set; } = string.Empty;
    public string RawDescription { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsGcd => ActionCategoryId is 2 or 3;

    [JsonIgnore]
    public bool IsOffGcd => ActionCategoryId == 4;

    [JsonIgnore]
    public int CastMs => Cast100ms * 100;

    [JsonIgnore]
    public int RecastMs => Recast100ms * 100;
}

public sealed class StatusRecord
{
    public uint Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public byte MaxStacks { get; set; }
    public byte StatusCategory { get; set; }
    public string Description { get; set; } = string.Empty;
}

public sealed class TraitRecord
{
    public uint Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public byte ClassJobId { get; set; }
    public byte Level { get; set; }
    public string Description { get; set; } = string.Empty;
}

public sealed class ParamGrowRecord
{
    public uint Level { get; set; }
    public int BaseSpeed { get; set; }
    public int LevelModifier { get; set; }
    public int HpModifier { get; set; }
    public int BaseMainStat { get; set; }
    public int BaseSubStat { get; set; }
}
