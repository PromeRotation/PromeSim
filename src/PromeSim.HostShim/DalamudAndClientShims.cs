using System.Collections;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Bindings.ImGui;
using PromeSim.Core.Engine;
using PromeSim.HostShim;

namespace Dalamud.Game
{
    public enum ClientLanguage
    {
        Japanese = 0,
        English = 1,
        German = 2,
        French = 3,
        ChineseSimplified = 4,
        ChineseTraditional = 5,
        Korean = 6,
        TraditionalChinese = 7,
    }
}

namespace Dalamud.Game.ClientState.Conditions
{
    public enum ConditionFlag
    {
        None = 0,
        NormalConditions = 1,
        Unconscious = 2,
        Emoting = 3,
        Mounted = 4,
        Crafting = 5,
        Gathering = 6,
        Occupied = 25,
        InCombat = 26,
        Casting = 27,
        BoundByDuty = 34,
        BetweenAreas = 45,
        Stealthed = 46,
        Jumping = 48,
        BetweenAreas51 = 51,
        BoundByDuty56 = 56,
        WatchingCutscene = 58,
        PvPDisplayActive = 62,
        InFlight = 77,
        WatchingCutscene78 = 78,
        InDeepDungeon = 79,
        Swimming = 80,
        Diving = 81,
        Casting87 = 87,
        BoundByDuty95 = 95,
    }
}

namespace Dalamud.Game.ClientState.JobGauge.Enums
{
    public enum DeliriumStep
    {
        ScarletDelirium = 0,
        Comeuppance = 1,
        Torcleaver = 2,
    }

    public enum BeastChakra : byte
    {
        None = 0,
        OpoOpo = 1,
        Raptor = 2,
        Coeurl = 3,
    }

    [Flags]
    public enum CanvasFlags : byte
    {
        None = 0,
        Pom = 1,
        Wing = 2,
        Claw = 4,
        Maw = 8,
        Weapon = 16,
        Landscape = 32,
    }

    [Flags]
    public enum CreatureFlags : byte
    {
        None = 0,
        Pom = 1,
        Wings = 2,
        Claw = 4,
        MooglePortait = 16,
        MadeenPortrait = 32,
    }

    public enum DreadCombo : byte
    {
        None = 0,
        Dreadwinder = 1,
        HuntersCoil = 2,
        SwiftskinsCoil = 3,
        PitOfDread = 4,
        HuntersDen = 5,
        SwiftskinsDen = 6,
    }

    [Flags]
    public enum Nadi : byte
    {
        None = 0,
        Lunar = 1,
        Solar = 2,
    }

    public enum SerpentCombo : byte
    {
        None = 0,
        DeathRattle = 1,
        LastLash = 2,
        FirstLegacy = 3,
        SecondLegacy = 4,
        ThirdLegacy = 5,
        FourthLegacy = 6,
    }
}

namespace Dalamud.Game.Text.SeStringHandling
{
    public abstract class Payload { }

    public sealed class SeString
    {
        public List<Payload> Payloads { get; }
        public string TextValue { get; }

        public SeString() : this(string.Empty) { }

        public SeString(string text)
        {
            Payloads = new List<Payload>();
            TextValue = text ?? string.Empty;
        }

        public SeString(List<Payload> payloads)
        {
            Payloads = payloads ?? new List<Payload>();
            TextValue = string.Empty;
        }

        public SeString(params Payload[] payloads)
        {
            Payloads = payloads?.ToList() ?? new List<Payload>();
            TextValue = string.Empty;
        }

        public static implicit operator SeString(string? text) => new(text ?? string.Empty);

        public byte[] Encode() => Encoding.UTF8.GetBytes(TextValue);

        public byte[] EncodeWithNullTerminator()
        {
            var bytes = Encoding.UTF8.GetBytes(TextValue);
            var result = new byte[bytes.Length + 1];
            Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
            return result;
        }

        public override string ToString() => TextValue;
    }
}

namespace Dalamud.Game.ClientState.Objects.Enums
{
    public enum ObjectKind : byte
    {
        None = 0,
        Pc = 1,
        BattleNpc = 2,
        EventNpc = 3,
        Treasure = 4,
        Aetheryte = 5,
        GatheringPoint = 6,
        EventObj = 7,
        Mount = 8,
        Companion = 9,
        Retainer = 10,
        AreaObject = 11,
        HousingEventObject = 12,
        Cutscene = 13,
        ReactionEventObject = 14,
        Ornament = 15,
        CardStand = 16,
        FollowMount = 17,
    }

    [Flags]
    public enum StatusFlags : byte
    {
        None = 0,
        Hostile = 1,
        InCombat = 2,
        WeaponOut = 4,
        OffhandOut = 8,
        PartyMember = 16,
        AllianceMember = 32,
        Friend = 64,
        IsCasting = 128,
    }
}

namespace Dalamud.Game.ClientState.Statuses
{
    public interface IStatus
    {
        uint StatusId { get; }
        ushort Param { get; }
        float RemainingTime { get; }
        uint SourceId { get; }
        Lumina.Excel.RowRef<Lumina.Excel.Sheets.Status> GameData { get; }
    }

    public sealed class SimStatusEntry : IStatus
    {
        public uint StatusId { get; }
        public ushort Param { get; }
        public float RemainingTime { get; }
        public uint SourceId { get; }
        public Lumina.Excel.RowRef<Lumina.Excel.Sheets.Status> GameData { get; }

        public SimStatusEntry(uint statusId, ushort param, float remainingTime, uint sourceId)
        {
            StatusId = statusId;
            Param = param;
            RemainingTime = remainingTime;
            SourceId = sourceId;
            GameData = new Lumina.Excel.RowRef<Lumina.Excel.Sheets.Status>(statusId, new Lumina.Excel.Sheets.Status { RowId = statusId });
        }
    }

    public sealed class StatusList : IEnumerable<IStatus>
    {
        private readonly IReadOnlyList<IStatus> _entries;
        public StatusList(IReadOnlyList<IStatus> entries) => _entries = entries;
        public IEnumerator<IStatus> GetEnumerator() => _entries.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

namespace Dalamud.Game.ClientState.Objects.Types
{
    public interface IGameObject
    {
        uint EntityId { get; }
        ulong GameObjectId { get; }
        uint BaseId { get; }
        bool IsDead { get; }
        bool IsTargetable { get; }
        Vector3 Position { get; }
        float Rotation { get; }
        float HitboxRadius { get; }
        Text.SeStringHandling.SeString Name { get; }
        Enums.ObjectKind ObjectKind { get; }
        ulong TargetObjectId { get; }
        IGameObject? TargetObject { get; }
    }

    public interface ICharacter : IGameObject
    {
        byte Level { get; }
        uint NameId { get; }
        uint CurrentHp { get; }
        uint MaxHp { get; }
        uint CurrentMp { get; }
        uint MaxMp { get; }
        Enums.StatusFlags StatusFlags { get; }
        Lumina.Excel.RowRef<Lumina.Excel.Sheets.ClassJob> ClassJob { get; }
    }

    public interface IBattleChara : ICharacter
    {
        bool IsCasting { get; }
        bool IsCastInterruptible { get; }
        byte CastActionType { get; }
        uint CastActionId { get; }
        ulong CastTargetObjectId { get; }
        float CurrentCastTime { get; }
        float BaseCastTime { get; }
        float TotalCastTime { get; }
        Statuses.StatusList StatusList { get; }
    }

    internal sealed class SimActorChara : SubKinds.IPlayerCharacter
    {
        private static readonly Text.SeStringHandling.SeString PlayerSeName = new("Player");
        private static readonly Text.SeStringHandling.SeString TargetSeName = new("Boss");
        private readonly bool _isPlayer;

        public SimActorChara(bool isPlayer) => _isPlayer = isPlayer;

        private SimWorld W => SimHostScope.RequireCurrent().World;

        public uint EntityId => _isPlayer ? 1u : 2u;
        public ulong GameObjectId => _isPlayer ? 1ul : 2ul;
        public uint BaseId => _isPlayer ? 0u : 1000u;
        public byte Level => (byte)W.Stats.Level;
        public uint NameId => _isPlayer ? 0u : 1000u;
        public uint CurrentHp => 100_000;
        public uint MaxHp => 100_000;
        public uint CurrentMp => (uint)W.Mp;
        public uint MaxMp => (uint)W.MaxMp;
        public bool IsDead => false;
        public bool IsTargetable => _isPlayer || W.IsBossTargetable;
        public bool IsCasting => _isPlayer && W.IsCasting;
        public bool IsCastInterruptible => false;
        public byte CastActionType => (byte)(IsCasting ? 1 : 0);
        public uint CastActionId => _isPlayer && W.IsCasting ? W.CastingActionId : 0u;
        public ulong CastTargetObjectId => IsCasting ? 2ul : 0ul;
        public float TotalCastTime => _isPlayer && W.IsCasting ? System.Math.Max(0, W.CastEndMs - W.CastStartMs) / 1000f : 0f;
        public float BaseCastTime => TotalCastTime;
        public float CurrentCastTime => _isPlayer && W.IsCasting ? System.Math.Max(0, W.NowMs - W.CastStartMs) / 1000f : 0f;
        public Vector3 Position => _isPlayer ? Vector3.Zero : new Vector3(W.Encounter.TargetDistanceMeters, 0f, 0f);
        public float Rotation => 0f;
        public float HitboxRadius => _isPlayer ? 0.5f : 2.0f;
        public Text.SeStringHandling.SeString Name => _isPlayer ? PlayerSeName : TargetSeName;
        public Enums.ObjectKind ObjectKind => _isPlayer ? Enums.ObjectKind.Pc : Enums.ObjectKind.BattleNpc;
        public ulong TargetObjectId => _isPlayer ? 2ul : 1ul;
        public IGameObject? TargetObject => _isPlayer ? PromeRotation.Core.Core.Target : PromeRotation.Core.Core.Me;

        public Enums.StatusFlags StatusFlags
        {
            get
            {
                var flags = _isPlayer ? Enums.StatusFlags.PartyMember : Enums.StatusFlags.Hostile;
                if (W.InCombat) flags |= Enums.StatusFlags.InCombat | Enums.StatusFlags.WeaponOut;
                if (IsCasting) flags |= Enums.StatusFlags.IsCasting;
                return flags;
            }
        }

        public Lumina.Excel.RowRef<Lumina.Excel.Sheets.ClassJob> ClassJob
            => new(W.Stats.JobId, new Lumina.Excel.Sheets.ClassJob { RowId = W.Stats.JobId });

        public Statuses.StatusList StatusList
        {
            get
            {
                var dict = _isPlayer ? W.SelfStatuses : W.TargetStatuses;
                var now = W.NowMs;
                var list = new List<Statuses.IStatus>(dict.Count);
                foreach (var st in dict.Values)
                {
                    if (st.ExpiresAtMs <= now) continue;
                    list.Add(new Statuses.SimStatusEntry(st.StatusId, (ushort)st.Stacks, (st.ExpiresAtMs - now) / 1000f, 1u));
                }
                return new Statuses.StatusList(list);
            }
        }
    }
}

namespace Dalamud.Game.ClientState.Objects.SubKinds
{
    public interface IPlayerCharacter : Types.IBattleChara { }
}

namespace Dalamud.Interface
{
    public interface IUiBuilder
    {
        event Action? Draw;
    }

    internal sealed class SimUiBuilder : IUiBuilder
    {
        public event Action? Draw { add { } remove { } }
    }
}

namespace Dalamud.Interface.Textures.TextureWraps
{
    public interface IDalamudTextureWrap
    {
        ImTextureID Handle { get; }
    }

    internal sealed class SimTextureWrap : IDalamudTextureWrap
    {
        public ImTextureID Handle => default;
    }
}

namespace Dalamud.Plugin
{
    public interface IDalamudPluginInterface
    {
        Interface.IUiBuilder UiBuilder { get; }
        DirectoryInfo ConfigDirectory { get; }
    }

    internal sealed class SimPluginInterface : IDalamudPluginInterface
    {
        public Interface.IUiBuilder UiBuilder { get; } = new Interface.SimUiBuilder();
        public DirectoryInfo ConfigDirectory { get; } = new(Path.Combine(Path.GetTempPath(), "PromeSim_ConfigShim"));
    }
}

namespace Dalamud.Plugin.Services
{
    public interface IChatGui
    {
        void Print(string message, string? messageTag = null, ushort? tagColor = null);
        void Print(Game.Text.SeStringHandling.SeString message);
        void PrintError(string message, string? messageTag = null, ushort? tagColor = null);
    }

    public interface IClientState
    {
        uint TerritoryType { get; }
        uint MapId { get; }
        bool IsLoggedIn { get; }
        bool IsPvP { get; }
        event Action<uint>? TerritoryChanged;
        event Action<uint>? MapIdChanged;
    }

    public interface ICondition
    {
        bool this[Game.ClientState.Conditions.ConditionFlag flag] { get; }
    }

    public interface IDataManager
    {
        Lumina.Excel.ExcelSheet<T> GetExcelSheet<T>(Game.ClientLanguage? language = null, string? name = null) where T : struct;
    }

    public interface IPluginLog
    {
        void Fatal(string messageTemplate, params object[] values);
        void Fatal(Exception? exception, string messageTemplate, params object[] values);
        void Error(string messageTemplate, params object[] values);
        void Error(Exception? exception, string messageTemplate, params object[] values);
        void Warning(string messageTemplate, params object[] values);
        void Warning(Exception? exception, string messageTemplate, params object[] values);
        void Information(string messageTemplate, params object[] values);
        void Information(Exception? exception, string messageTemplate, params object[] values);
        void Info(string messageTemplate, params object[] values);
        void Info(Exception? exception, string messageTemplate, params object[] values);
        void Debug(string messageTemplate, params object[] values);
        void Debug(Exception? exception, string messageTemplate, params object[] values);
        void Verbose(string messageTemplate, params object[] values);
        void Verbose(Exception? exception, string messageTemplate, params object[] values);
    }

    public interface IObjectTable : IEnumerable<Game.ClientState.Objects.Types.IGameObject>
    {
        nint Address { get; }
        int Length { get; }
        Game.ClientState.Objects.SubKinds.IPlayerCharacter? LocalPlayer { get; }
        Game.ClientState.Objects.Types.IGameObject? this[int index] { get; }
        Game.ClientState.Objects.Types.IGameObject? SearchById(ulong gameObjectId);
        Game.ClientState.Objects.Types.IGameObject? SearchByEntityId(uint entityId);
    }
}

namespace ECommons.ExcelServices
{
    public enum Job : uint
    {
        ADV = 0,
        GLA = 1,
        PGL = 2,
        MRD = 3,
        LNC = 4,
        ARC = 5,
        CNJ = 6,
        THM = 7,
        CRP = 8,
        BSM = 9,
        ARM = 10,
        GSM = 11,
        LTW = 12,
        WVR = 13,
        ALC = 14,
        CUL = 15,
        MIN = 16,
        BTN = 17,
        FSH = 18,
        PLD = 19,
        MNK = 20,
        WAR = 21,
        DRG = 22,
        BRD = 23,
        WHM = 24,
        BLM = 25,
        ACN = 26,
        SMN = 27,
        SCH = 28,
        ROG = 29,
        NIN = 30,
        MCH = 31,
        DRK = 32,
        AST = 33,
        SAM = 34,
        RDM = 35,
        BLU = 36,
        GNB = 37,
        DNC = 38,
        RPR = 39,
        SGE = 40,
        VPR = 41,
        PCT = 42,
    }

    public static class ExcelActionHelper
    {
        public static string GetActionName(Lumina.Excel.Sheets.Action? action, bool includeId = false)
        {
            if (action == null) return string.Empty;
            return GetActionName(action.Value.RowId, includeId);
        }

        public static string GetActionName(uint id, bool includeId = false)
        {
            var name = SimHostScope.Current?.World.Rules.GetAction(id)?.Name
                ?? SimHostScope.Current?.World.Snapshot?.Actions.GetValueOrDefault(id)?.Name
                ?? $"Action#{id}";
            return includeId ? $"{name} ({id})" : name;
        }

        public static float GetActionCooldown(uint id)
            => PromeRotation.Helpers.ActionHelper.GetActionRecastTime(id);
    }

    public static class ExcelJobHelper
    {
        private static readonly Dictionary<uint, string> JobNamesById = new()
        {
            [0] = "ADV", [1] = "GLA", [2] = "PGL", [3] = "MRD", [4] = "LNC", [5] = "ARC",
            [6] = "CNJ", [7] = "THM", [8] = "CRP", [9] = "BSM", [10] = "ARM", [11] = "GSM",
            [12] = "LTW", [13] = "WVR", [14] = "ALC", [15] = "CUL", [16] = "MIN", [17] = "BTN",
            [18] = "FSH", [19] = "PLD", [20] = "MNK", [21] = "WAR", [22] = "DRG", [23] = "BRD",
            [24] = "WHM", [25] = "BLM", [26] = "ACN", [27] = "SMN", [28] = "SCH", [29] = "ROG",
            [30] = "NIN", [31] = "MCH", [32] = "DRK", [33] = "AST", [34] = "SAM", [35] = "RDM",
            [36] = "BLU", [37] = "GNB", [38] = "DNC", [39] = "RPR", [40] = "SGE", [41] = "VPR",
            [42] = "PCT",
        };

        public static string GetJobNameById(uint id)
            => JobNamesById.TryGetValue(id, out var abbr) ? abbr : id.ToString();

        public static Lumina.Excel.Sheets.ClassJob? GetJobById(uint id)
            => JobNamesById.ContainsKey(id) ? new Lumina.Excel.Sheets.ClassJob { RowId = id } : null;

        public static bool TryGetJobById(uint id, out Lumina.Excel.Sheets.ClassJob job)
        {
            if (JobNamesById.ContainsKey(id))
            {
                job = new Lumina.Excel.Sheets.ClassJob { RowId = id };
                return true;
            }
            job = default;
            return false;
        }

        public static bool IsTank(Job job) => job is Job.GLA or Job.MRD or Job.PLD or Job.WAR or Job.DRK or Job.GNB;
        public static bool IsHealer(Job job) => job is Job.CNJ or Job.WHM or Job.SCH or Job.AST or Job.SGE;
        public static bool IsMeleeDps(Job job) => job is Job.PGL or Job.LNC or Job.ROG or Job.MNK or Job.DRG or Job.NIN or Job.SAM or Job.RPR or Job.VPR;
        public static bool IsPhysicalRangedDps(Job job) => job is Job.ARC or Job.BRD or Job.MCH or Job.DNC;
        public static bool IsMagicalRangedDps(Job job) => job is Job.THM or Job.ACN or Job.BLM or Job.SMN or Job.RDM or Job.BLU or Job.PCT;
        public static bool IsRangedDps(Job job) => IsPhysicalRangedDps(job) || IsMagicalRangedDps(job);
        public static bool IsDps(Job job) => IsMeleeDps(job) || IsRangedDps(job);
        public static bool IsCombat(Job job) => IsTank(job) || IsHealer(job) || IsDps(job);
    }
}

namespace ECommons.Logging
{
    public static class PluginLog
    {
        public static void Information(string message) { }
        public static void Warning(string message) { }
        public static void Error(string message) { }
        public static void Fatal(string message) { }
        public static void Debug(string message) { }
        public static void Verbose(string message) { }
        public static void LogInformation(string message) { }
        public static void LogWarning(string message) { }
        public static void LogError(string message) { }
        public static void LogFatal(string message) { }
        public static void LogDebug(string message) { }
        public static void LogVerbose(string message) { }
        public static void Log(string message) { }
    }
}

namespace Lumina.Excel
{
    public readonly struct RowRef<T> where T : struct
    {
        public uint RowId { get; }
        public T Value { get; }

        public RowRef(uint rowId, T value = default)
        {
            RowId = rowId;
            Value = value;
        }
    }

    public sealed class ExcelSheet<T> : IEnumerable<T> where T : struct
    {
        private readonly Func<uint, T?> _getter;
        public ExcelSheet(Func<uint, T?> getter) => _getter = getter;

        public T? GetRowOrDefault(uint rowId) => _getter(rowId);
        public T GetRow(uint rowId) => _getter(rowId) ?? default;
        public bool TryGetRow(uint rowId, out T row)
        {
            var found = _getter(rowId);
            if (found.HasValue)
            {
                row = found.Value;
                return true;
            }
            row = default;
            return false;
        }
        public bool HasRow(uint rowId) => _getter(rowId).HasValue;

        public IEnumerator<T> GetEnumerator() { yield break; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

namespace Lumina.Excel.Sheets
{
    public struct Action
    {
        public uint RowId { get; set; }
        public byte ClassJobLevel { get; set; }
        public byte MaxCharges { get; set; }
        public byte CooldownGroup { get; set; }
    }

    public struct ClassJob
    {
        public uint RowId { get; set; }
    }

    public struct Status
    {
        public uint RowId { get; set; }
        public bool CanDispel { get; set; }
    }

    public struct ContentMemberType
    {
        public byte TanksPerParty { get; set; }
        public byte HealersPerParty { get; set; }
        public byte MeleesPerParty { get; set; }
        public byte RangedPerParty { get; set; }
        public byte PartyCount { get; set; }
    }

    public readonly struct ContentMemberTypeRef
    {
        public uint RowId { get; init; }
        public ContentMemberType Value { get; init; }
    }

    public readonly struct TerritoryRef
    {
        public uint RowId { get; init; }
    }

    public struct ContentFinderCondition
    {
        public TerritoryRef TerritoryType { get; set; }
        public ContentMemberTypeRef ContentMemberType { get; set; }
    }
}

namespace ECommons.DalamudServices
{
    public static class Svc
    {
        public static SimPlayerState PlayerState { get; } = new();
        public static Dalamud.Plugin.Services.ICondition Condition { get; set; } = new SimCondition();
        public static Dalamud.Plugin.Services.IClientState ClientState { get; set; } = new SimClientState();
        public static Dalamud.Plugin.Services.IDataManager Data { get; set; } = new SimDataManager();
        public static Dalamud.Plugin.Services.IChatGui Chat { get; set; } = new SimChatGui();
        public static Dalamud.Plugin.Services.IPluginLog Log { get; set; } = new SimPluginLog();
        public static Dalamud.Plugin.IDalamudPluginInterface PluginInterface { get; set; } = new Dalamud.Plugin.SimPluginInterface();
        public static Dalamud.Plugin.Services.IObjectTable Objects { get; set; } = new SimObjectTable();
    }

    public sealed class SimPlayerState
    {
        public int EffectiveLevel => SimHostScope.Current?.World.Stats.Level ?? 100;
    }

    public sealed class SimCondition : Dalamud.Plugin.Services.ICondition
    {
        public bool this[Dalamud.Game.ClientState.Conditions.ConditionFlag flag] => flag switch
        {
            Dalamud.Game.ClientState.Conditions.ConditionFlag.InCombat => SimHostScope.Current?.World.InCombat ?? false,
            Dalamud.Game.ClientState.Conditions.ConditionFlag.Casting => SimHostScope.Current?.World.IsCasting ?? false,
            Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty => true,
            _ => false,
        };
    }

    public sealed class SimClientState : Dalamud.Plugin.Services.IClientState
    {
        public uint TerritoryType => 1000;
        public uint MapId => 0;
        public bool IsLoggedIn => true;
        public bool IsPvP => false;
        public event Action<uint>? TerritoryChanged { add { } remove { } }
        public event Action<uint>? MapIdChanged { add { } remove { } }
    }

    public sealed class SimChatGui : Dalamud.Plugin.Services.IChatGui
    {
        public void Print(string message, string? messageTag = null, ushort? tagColor = null) { }
        public void Print(Dalamud.Game.Text.SeStringHandling.SeString message) { }
        public void PrintError(string message, string? messageTag = null, ushort? tagColor = null) { }
    }

    public sealed class SimPluginLog : Dalamud.Plugin.Services.IPluginLog
    {
        public void Fatal(string messageTemplate, params object[] values) { }
        public void Fatal(Exception? exception, string messageTemplate, params object[] values) { }
        public void Error(string messageTemplate, params object[] values) { }
        public void Error(Exception? exception, string messageTemplate, params object[] values) { }
        public void Warning(string messageTemplate, params object[] values) { }
        public void Warning(Exception? exception, string messageTemplate, params object[] values) { }
        public void Information(string messageTemplate, params object[] values) { }
        public void Information(Exception? exception, string messageTemplate, params object[] values) { }
        public void Info(string messageTemplate, params object[] values) { }
        public void Info(Exception? exception, string messageTemplate, params object[] values) { }
        public void Debug(string messageTemplate, params object[] values) { }
        public void Debug(Exception? exception, string messageTemplate, params object[] values) { }
        public void Verbose(string messageTemplate, params object[] values) { }
        public void Verbose(Exception? exception, string messageTemplate, params object[] values) { }
    }

    public sealed class SimObjectTable : Dalamud.Plugin.Services.IObjectTable
    {
        public nint Address => nint.Zero;
        public int Length => PromeRotation.Core.Core.Target != null ? 2 : (PromeRotation.Core.Core.Me != null ? 1 : 0);
        public Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter? LocalPlayer
            => PromeRotation.Core.Core.Me as Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter;

        public Dalamud.Game.ClientState.Objects.Types.IGameObject? this[int index] => index switch
        {
            0 => PromeRotation.Core.Core.Me,
            1 => PromeRotation.Core.Core.Target,
            _ => null,
        };

        public Dalamud.Game.ClientState.Objects.Types.IGameObject? SearchById(ulong gameObjectId) => gameObjectId switch
        {
            1ul => PromeRotation.Core.Core.Me,
            2ul => PromeRotation.Core.Core.Target,
            _ => null,
        };

        public Dalamud.Game.ClientState.Objects.Types.IGameObject? SearchByEntityId(uint entityId) => entityId switch
        {
            1u => PromeRotation.Core.Core.Me,
            2u => PromeRotation.Core.Core.Target,
            _ => null,
        };

        public IEnumerator<Dalamud.Game.ClientState.Objects.Types.IGameObject> GetEnumerator()
        {
            if (PromeRotation.Core.Core.Me is { } me) yield return me;
            if (PromeRotation.Core.Core.Target is { } target) yield return target;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public sealed class SimDataManager : Dalamud.Plugin.Services.IDataManager
    {
        public Lumina.Excel.ExcelSheet<T> GetExcelSheet<T>(Dalamud.Game.ClientLanguage? language = null, string? name = null) where T : struct
        {
            if (typeof(T) == typeof(Lumina.Excel.Sheets.Action))
            {
                return (Lumina.Excel.ExcelSheet<T>)(object)new Lumina.Excel.ExcelSheet<Lumina.Excel.Sheets.Action>(id =>
                {
                    var ctx = SimHostScope.Current;
                    if (ctx?.World.Snapshot != null && ctx.World.Snapshot.Actions.TryGetValue(id, out var a))
                    {
                        return new Lumina.Excel.Sheets.Action
                        {
                            RowId = a.Id,
                            ClassJobLevel = a.ClassJobLevel,
                            MaxCharges = a.MaxCharges,
                            CooldownGroup = a.CooldownGroup,
                        };
                    }

                    var rule = ctx?.World.Rules.GetAction(id);
                    var effCharges = ctx != null ? ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, id) : (rule?.MaxCharges ?? 1);
                    return new Lumina.Excel.Sheets.Action
                    {
                        RowId = id,
                        ClassJobLevel = 1,
                        MaxCharges = (byte)System.Math.Clamp(effCharges, 1, 255),
                        CooldownGroup = rule?.CooldownGroup ?? 58,
                    };
                });
            }

            return new Lumina.Excel.ExcelSheet<T>(_ => null);
        }
    }
}

namespace FFXIVClientStructs.FFXIV.Client.Game
{
    public enum ActionType : uint
    {
        None = 0,
        Action = 1,
        Item = 2,
        EventItem = 3,
        EventAction = 4,
        GeneralAction = 5,
        BuddyAction = 6,
        MainCommand = 7,
        Companion = 8,
        CraftAction = 9,
        Unk10 = 10,
        PetAction = 11,
        Unk12 = 12,
        Mount = 13,
        PvPAction = 14,
        FieldMarker = 15,
        ChocoboRaceAbility = 16,
        ChocoboRaceItem = 17,
        Unk18 = 18,
        BgcArmyAction = 19,
        Ornament = 20,
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RecastDetail
    {
        public bool IsActive;
        public uint ActionId;
        public float Elapsed;
        public float Total;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ComboDetail
    {
        public float Timer;
        public uint Action;
    }

    public unsafe struct ActionManager
    {
        public struct CastTimeProc { }

        public ComboDetail Combo;
        public uint QueuedComboRouteId;

        private const int MaxRecastGroups = 128;

        [ThreadStatic]
        private static nint _threadActionManagerPtr;

        [ThreadStatic]
        private static nint _threadRecastBuffer;

        private static RecastDetail* GetThreadRecastBuffer()
        {
            if (_threadRecastBuffer == 0)
                _threadRecastBuffer = (nint)NativeMemory.AllocZeroed(MaxRecastGroups, (nuint)sizeof(RecastDetail));
            return (RecastDetail*)_threadRecastBuffer;
        }

        public static ActionManager* Instance()
        {
            if (_threadActionManagerPtr == 0)
                _threadActionManagerPtr = (nint)NativeMemory.AllocZeroed(1, (nuint)sizeof(ActionManager));

            var ptr = (ActionManager*)_threadActionManagerPtr;
            var ctx = SimHostScope.Current;
            if (ctx != null && ctx.World.LastComboActionId != 0 && ctx.World.NowMs < ctx.World.ComboExpiresAtMs)
            {
                ptr->Combo.Action = ctx.World.LastComboActionId;
                ptr->Combo.Timer = (ctx.World.ComboExpiresAtMs - ctx.World.NowMs) / 1000f;
            }
            else
            {
                ptr->Combo.Action = 0;
                ptr->Combo.Timer = 0f;
            }

            return ptr;
        }

        public uint GetActionStatus(
            ActionType actionType,
            uint actionId,
            ulong targetId = 0xE0000000,
            bool checkSafe = true,
            bool checkRecastActive = true,
            uint* outOptExtraInfo = null)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 572;

            if (actionType == ActionType.Item)
            {
                return ctx.World.NowMs + ctx.World.CooldownToleranceMs >= ctx.World.PotionReadyAtMs ? 0u : 582u;
            }

            if (actionType != ActionType.Action)
                return 0u;

            if (!ctx.JobModule.IsActionUnlocked(ctx.World, actionId))
                return 573u;

            if (!checkRecastActive)
            {
                // 只检查基础可执行条件（不校验冷却），近似放行
                return ctx.JobModule.CanExecute(ctx.World, actionId, out _) ? 0u : 573u;
            }

            return ctx.JobModule.CanExecute(ctx.World, actionId, out _) ? 0u : 582u;
        }

        public RecastDetail* GetRecastGroupDetail(int recastGroup)
        {
            var buf = GetThreadRecastBuffer();
            var idx = System.Math.Clamp(recastGroup, 0, MaxRecastGroups - 1);
            var slot = buf + idx;
            *slot = default;

            var ctx = SimHostScope.Current;
            if (ctx == null)
                return slot;

            // FFXIVClientStructs GetRecastGroupDetail 使用 0-based 冷却组号（公共 GCD=57，其余为 Lumina CooldownGroup - 1）
            if (recastGroup == SimWorld.GcdCooldownGroup - 1 || recastGroup == SimWorld.GcdCooldownGroup)
            {
                var remainMs = ctx.World.GcdRemainMs;
                var totalMs = ctx.World.BaseGcdMs;
                slot->IsActive = remainMs > 0;
                slot->ActionId = ctx.World.LastGcdActionId;
                slot->Total = totalMs / 1000f;
                slot->Elapsed = System.Math.Max(0, totalMs - remainMs) / 1000f;
                return slot;
            }

            if (ctx.World.Cooldowns.TryGetValue((byte)(recastGroup + 1), out var cd)
                || ctx.World.Cooldowns.TryGetValue((byte)recastGroup, out cd))
            {
                var remainMs = cd.GetCooldownRemainMs(ctx.World.NowMs);
                var totalChargeMs = (long)cd.RecastPerChargeMs * cd.MaxCharges;
                var fullRemainMs = System.Math.Max(0, cd.FullRechargeAtMs - ctx.World.NowMs);
                slot->IsActive = fullRemainMs > 0;
                slot->ActionId = cd.LastActionId;
                slot->Total = totalChargeMs / 1000f;
                slot->Elapsed = System.Math.Max(0, totalChargeMs - fullRemainMs) / 1000f;
                if (remainMs <= 0 && cd.MaxCharges == 1)
                {
                    slot->IsActive = false;
                    slot->Elapsed = slot->Total;
                }
            }

            return slot;
        }

        public static int GetAdjustedCastTime(ActionType actionType, uint actionId, bool applyProcs = true, CastTimeProc* outOptProc = null)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null || actionType != ActionType.Action) return 0;
            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            return rule?.CastMs ?? 0;
        }

        public static int GetAdjustedRecastTime(ActionType actionType, uint actionId, bool applyProcs = true)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 2500;
            if (actionType == ActionType.Item) return ctx.World.Stats.PotionCooldownMs;
            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            if (rule == null) return 2500;
            if (rule.IsGcd && rule.CooldownGroup == SimWorld.GcdCooldownGroup)
                return ctx.World.BaseGcdMs;
            if (ctx.World.Cooldowns.TryGetValue(rule.CooldownGroup, out var existingCd) && existingCd.RecastPerChargeMs > 0)
                return existingCd.RecastPerChargeMs;
            return rule.BaseRecastMs;
        }

        public uint GetCurrentCharges(uint actionId)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 0;
            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            if (rule == null) return 0;
            var maxChg = ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, resolved);
            var cd = ctx.World.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
            return (uint)cd.GetAvailableWholeCharges(ctx.World.NowMs);
        }

        public static ushort GetMaxCharges(uint actionId, uint level)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 1;
            return (ushort)ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, actionId);
        }
    }
}
