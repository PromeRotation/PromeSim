using System.Collections;
using System.Numerics;
using System.Runtime.InteropServices;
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

namespace Dalamud.Game.ClientState.Objects.Enums
{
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
        float HitboxRadius { get; }
        IGameObject? TargetObject { get; }
    }

    public interface ICharacter : IGameObject
    {
        byte Level { get; }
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
        uint CastActionId { get; }
        Statuses.StatusList StatusList { get; }
    }

    internal sealed class SimActorChara : SubKinds.IPlayerCharacter
    {
        private readonly bool _isPlayer;

        public SimActorChara(bool isPlayer) => _isPlayer = isPlayer;

        private SimWorld W => SimHostScope.RequireCurrent().World;

        public uint EntityId => _isPlayer ? 1u : 2u;
        public ulong GameObjectId => _isPlayer ? 1ul : 2ul;
        public uint BaseId => _isPlayer ? 0u : 1000u;
        public byte Level => (byte)W.Stats.Level;
        public uint CurrentHp => 100_000;
        public uint MaxHp => 100_000;
        public uint CurrentMp => (uint)W.Mp;
        public uint MaxMp => (uint)W.MaxMp;
        public bool IsDead => false;
        public bool IsTargetable => _isPlayer || W.IsBossTargetable;
        public bool IsCasting => _isPlayer && W.IsCasting;
        public uint CastActionId => _isPlayer && W.IsCasting ? W.CastingActionId : 0u;
        public Vector3 Position => _isPlayer ? Vector3.Zero : new Vector3(W.Encounter.TargetDistanceMeters, 0f, 0f);
        public float HitboxRadius => _isPlayer ? 0.5f : 2.0f;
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
        void PrintError(string message, string? messageTag = null, ushort? tagColor = null);
    }

    public interface IClientState
    {
        uint TerritoryType { get; }
        bool IsPvP { get; }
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
        void Info(string messageTemplate, params object[] values);
    }
}

namespace ECommons.ExcelServices
{
    public enum Job : uint
    {
        PLD = 19,
        WAR = 21,
        DRK = 32,
        GNB = 37,
    }

    public static class ExcelActionHelper
    {
        public static string GetActionName(Lumina.Excel.Sheets.Action? action, bool includeId = false)
        {
            if (action == null) return string.Empty;
            var id = action.Value.RowId;
            var name = SimHostScope.Current?.World.Rules.GetAction(id)?.Name
                ?? SimHostScope.Current?.World.Snapshot?.Actions.GetValueOrDefault(id)?.Name
                ?? $"Action#{id}";
            return includeId ? $"{name} ({id})" : name;
        }
    }
}

namespace ECommons.Logging
{
    public static class PluginLog
    {
        public static void Information(string message) { }
        public static void Warning(string message) { }
        public static void Error(string message) { }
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
        public static Dalamud.Plugin.Services.ICondition Condition { get; } = new SimCondition();
        public static Dalamud.Plugin.Services.IClientState ClientState { get; } = new SimClientState();
        public static Dalamud.Plugin.Services.IDataManager Data { get; } = new SimDataManager();
        public static Dalamud.Plugin.Services.IChatGui Chat { get; } = new SimChatGui();
        public static Dalamud.Plugin.Services.IPluginLog Log { get; } = new SimPluginLog();
        public static Dalamud.Plugin.IDalamudPluginInterface PluginInterface { get; } = new Dalamud.Plugin.SimPluginInterface();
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
        public bool IsPvP => false;
    }

    public sealed class SimChatGui : Dalamud.Plugin.Services.IChatGui
    {
        public void PrintError(string message, string? messageTag = null, ushort? tagColor = null) { }
    }

    public sealed class SimPluginLog : Dalamud.Plugin.Services.IPluginLog
    {
        public void Info(string messageTemplate, params object[] values) { }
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

    public unsafe struct ActionManager
    {
        public struct CastTimeProc { }

        private static readonly nint DummyPtr = Marshal.AllocHGlobal(16);
        private const int MaxRecastGroups = 128;

        [ThreadStatic]
        private static nint _threadRecastBuffer;

        private static RecastDetail* GetThreadRecastBuffer()
        {
            if (_threadRecastBuffer == 0)
                _threadRecastBuffer = (nint)NativeMemory.AllocZeroed(MaxRecastGroups, (nuint)sizeof(RecastDetail));
            return (RecastDetail*)_threadRecastBuffer;
        }

        public static ActionManager* Instance() => (ActionManager*)DummyPtr;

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
