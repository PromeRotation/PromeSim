using System.Numerics;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons.DalamudServices;
using PromeRotation.Data;
using PromeSim.Core.Engine;
using PromeSim.HostShim;

namespace PromeRotation
{
    public sealed class Plugin
    {
        public static Plugin Instance { get; set; } = new();

        public IDalamudPluginInterface PluginInterface { get; set; } = Svc.PluginInterface;
        public IClientState ClientState { get; set; } = Svc.ClientState;
        public IDataManager DataManager { get; set; } = Svc.Data;
        public IPluginLog Log { get; set; } = Svc.Log;
        public LogSystem.LogSystemService LogSystem { get; set; } = new();

        public void SavePluginSettings() { }
        public void Dispose() { }
    }
}

namespace PromeRotation.Rotation
{
    public enum AcrContentScope
    {
        Unspecified = 0,
        Routine = 1,
        HighEnd = 2,
        All = 3,
        PvP = 4,
    }

    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class RotationMetadataAttribute : Attribute
    {
        public uint JobId { get; }
        public string RotationName { get; }
        public string Author { get; }
        public string Version { get; }
        public AcrContentScope ContentScope { get; set; }

        public RotationMetadataAttribute(uint jobId, string rotationName, string author, string version)
        {
            JobId = jobId;
            RotationName = rotationName;
            Author = author;
            Version = version;
        }
    }

    public interface IRotation
    {
        PAction? NextAlways();
        PAction? NextGcd();
        PAction? NextOffGcd();
        void UpdateDebugStatus();
        IOpener? GetOpener();
        IRotationEventHandler? GetEventHandler();
        void DrawSettings();
        void DrawQTs();
    }

    public interface IRotationEventHandler
    {
        void OnUpdate();
        void OnOutOfBattleUpdate();
        void OnBattleStarted();
        void OnBattleUpdate();
        void OnNoTarget();
        void OnBattleEnded();
        void OnTerritoryChanged(ushort territoryType);
    }

    public interface IRotationLifecycle
    {
        void OnEnterAcr();
        void OnExitAcr();
    }

    public interface IRotationMeta
    {
        static abstract IReadOnlyDictionary<string, bool> QtList { get; }
        static abstract IReadOnlyDictionary<string, Type> Openers { get; }
    }
}

namespace PromeRotation.Resolvers
{
    public static class TargetResolver
    {
        public static IBattleChara? Resolve(ActionTargetType targetType)
            => targetType == ActionTargetType.Self ? Core.Core.Me : Core.Core.Target;
    }
}

namespace PromeRotation.Helpers
{
    public static class HackHelper
    {
        public static Task TeleportWithReturn(Vector3 pos, Vector3 retPos, int delayMs) => Task.CompletedTask;
    }

    public static class HintHelper
    {
        public enum HintType
        {
            Warning = 0,
            Info = 1,
        }

        public static void ShowToast2(string message, float duration = 2f, HintType type = HintType.Info) { }
    }

    public static class IconHelper
    {
        private static readonly IDalamudTextureWrap DummyIcon = new SimTextureWrap();
        public static IDalamudTextureWrap GetActionIcon(uint actionId) => DummyIcon;
        public static IDalamudTextureWrap GetGameIcon(uint iconId) => DummyIcon;
    }

    public static class LimitBreakHelper
    {
        public static uint GetLimitBreakActionId() => 0u;
    }

    public static class PartyHelper
    {
        public static List<IBattleChara> GetParty()
        {
            var me = Core.Core.Me;
            return me != null ? [me] : [];
        }

        public static IReadOnlyList<IBattleChara> GetSortedParty() => GetParty();
        public static List<IBattleChara> GetUIParty() => GetParty();
        public static IBattleChara? GetPartyMember(int index) => index == 0 ? Core.Core.Me : null;

        public static ActionTargetType GetTargetTypeByIndex(int index) => index switch
        {
            0 => ActionTargetType.Self,
            1 => ActionTargetType.PartyMember2,
            2 => ActionTargetType.PartyMember3,
            3 => ActionTargetType.PartyMember4,
            4 => ActionTargetType.PartyMember5,
            5 => ActionTargetType.PartyMember6,
            6 => ActionTargetType.PartyMember7,
            7 => ActionTargetType.PartyMember8,
            _ => ActionTargetType.Self,
        };

        public static float GetHpPercent(IBattleChara? chara)
            => chara is { MaxHp: > 0 } ? (float)chara.CurrentHp * 100f / chara.MaxHp : 0f;

        public static float GetMpPercent(IBattleChara? chara)
            => chara is { MaxMp: > 0 } ? (float)chara.CurrentMp * 100f / chara.MaxMp : 0f;

        public static float GetPartyMemberHpPercent(int index) => GetHpPercent(GetPartyMember(index));
        public static float GetPartyMemberMpPercent(int index) => GetMpPercent(GetPartyMember(index));

        public static ActionTargetType? FindPartyMemberWithStatus(uint statusId, bool includeSelf = true)
            => includeSelf && StatusHelper.HasStatus(Core.Core.Me, statusId) ? ActionTargetType.Self : null;

        public static IBattleChara? FindPartyMemberCharWithStatus(uint statusId, bool includeSelf = true)
            => includeSelf && StatusHelper.HasStatus(Core.Core.Me, statusId) ? Core.Core.Me : null;

        public static ActionTargetType GetLowestHpPartyMember() => ActionTargetType.Self;
    }

    public static class StatusHelper
    {
        public static bool HasStatus(IBattleChara? chara, uint statusId)
        {
            if (chara == null) return false;
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return true;
            return false;
        }

        public static float GetStatusLeftTime(IBattleChara? chara, uint statusId)
        {
            if (chara == null) return 0f;
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return st.RemainingTime;
            return 0f;
        }

        public static int GetStatusStack(IBattleChara? chara, uint statusId)
        {
            if (chara == null) return 0;
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return st.Param;
            return 0;
        }

        public static uint GetStatusSourceEntityId(IBattleChara? chara, uint statusId)
        {
            if (chara == null) return 0u;
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return st.SourceId;
            return 0u;
        }

        public static bool HasStatusWithSource(IBattleChara? chara, uint statusId, uint sourceEntityId)
        {
            if (chara == null) return false;
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId && st.SourceId == sourceEntityId) return true;
            return false;
        }
    }

    public static class TargetHelper
    {
        public static uint EnemyIn5m() => (uint)(SimHostScope.Current?.World.CurrentTargetCount ?? 0);
        public static uint EnemyInRange(float range) => (uint)(SimHostScope.Current?.World.CurrentTargetCount ?? 0);
        public static uint EnemyInRangeTarget(IBattleChara? target, float range) => (uint)(SimHostScope.Current?.World.CurrentTargetCount ?? 0);
        public static IBattleChara? GetMostCanTargetObjects(uint actionId, int count, float angle = 0f)
            => (SimHostScope.Current?.World.CurrentTargetCount ?? 0) >= count ? Core.Core.Target : null;
        public static int GetEnemyCountInsideCircle(IBattleChara? target, float radius)
            => SimHostScope.Current?.World.CurrentTargetCount ?? 0;
        public static int GetEnemyCountInsideRect(IBattleChara? me, IBattleChara? target, float length, float width)
            => SimHostScope.Current?.World.CurrentTargetCount ?? 0;
        public static int GetEnemyCountInsideSector(IBattleChara? origin, IBattleChara? target, float range, float angle)
            => SimHostScope.Current?.World.CurrentTargetCount ?? 0;
        public static Positional GetTargetPositional() => Positional.Rear;
        public static Vector3 GetStancePoint(IBattleChara? target, Positional pos) => Vector3.Zero;
        public static bool HasPositionalRequirement(IBattleChara? target) => true;
        public static bool TargetHasInvincibilityStatus(IBattleChara? target)
            => target == null || !(SimHostScope.Current?.World.IsBossTargetable ?? true);
        public static IBattleChara? FindNpcByBaseId(uint baseId) => null;
        public static IBattleChara? FindTargetableNpc(uint dataId, string? name = null, bool nearest = true) => null;
        public static List<IBattleChara> FindNpcsByBaseId(uint baseId) => [];
        public static bool IsAllBossUntargetable() => !(SimHostScope.Current?.World.IsBossTargetable ?? true);
    }

    public static partial class JobGaugeHelper
    {
        private static SimWorld? W => SimHostScope.Current?.World;

        public static class GNB
        {
            public static byte Ammo => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 3);
            public static byte AmmoComboStep => (byte)(W?.JobComboStage ?? 0);
        }

        public static class DNC
        {
            private static uint MapDanceStepToActionId(int step) => step switch
            {
                1 => 15999u, // 蔷薇曲脚 Emboite
                2 => 16000u, // 小鸟交错步 Entrechat
                3 => 16001u, // 绿叶小踢腿 Jete
                4 => 16002u, // 金冠趾尖转 Pirouette
                _ => 0u,
            };

            public static bool IsDancing => (W?.GetJobInt("dnc_dancing") ?? 0) != 0;
            public static byte Esprit => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
            public static byte Feathers => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 4);
            public static uint CompletedSteps => (uint)(W?.GetJobInt("dnc_done") ?? 0);
            public static uint NextStep => MapDanceStepToActionId(W?.GetJobInt("dnc_next") ?? 0);
            public static uint[] Steps => W == null
                ? Array.Empty<uint>()
                : [MapDanceStepToActionId(W.GetJobInt("dnc_step0")), MapDanceStepToActionId(W.GetJobInt("dnc_step1")), MapDanceStepToActionId(W.GetJobInt("dnc_step2")), MapDanceStepToActionId(W.GetJobInt("dnc_step3"))];
        }

        public static class DRG
        {
            public static bool IsLOTDActive => (W?.GetJobTimerRemainMs("drg_lotd") ?? 0) > 0;
            public static byte EyeCount => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 2);
            public static byte FirstmindsFocusCount => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 2);
            public static float LOTDTimer => (W?.GetJobTimerRemainMs("drg_lotd") ?? 0) / 1000f;
        }

        public static class MCH
        {
            public static bool IsRobotActive => (W?.GetJobTimerRemainMs("mch_robot") ?? 0) > 0;
            public static byte Battery => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 100);
            public static byte Heat => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
        }

        public static class MNK
        {
            public static byte Chakra => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 5);
            public static float BlitzTimeRemaining => (W?.GetJobTimerRemainMs("mnk_blitz") ?? 0) / 1000f;
            public static int CoeurlFury => W?.GetJobInt("mnk_coeurl") ?? 0;
            public static int OpoOpoFury => W?.GetJobInt("mnk_opo") ?? 0;
            public static int RaptorFury => W?.GetJobInt("mnk_raptor") ?? 0;
            public static BeastChakra[] BeastChakra
            {
                get
                {
                    var w = W;
                    if (w == null) return Array.Empty<BeastChakra>();
                    return [(BeastChakra)w.GetJobInt("mnk_bc0"), (BeastChakra)w.GetJobInt("mnk_bc1"), (BeastChakra)w.GetJobInt("mnk_bc2")];
                }
            }
            public static Nadi Nadi => (Nadi)(W?.GetJobInt("mnk_nadi") ?? 0);
        }

        public static class NIN
        {
            public static byte Kazematoi => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 5);
            public static byte Ninki => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
        }

        public static class PCT
        {
            public static CanvasFlags CanvasFlags => (CanvasFlags)(W?.GetJobInt("pct_canvas") ?? 0);
            public static CreatureFlags CreatureFlags => (CreatureFlags)(W?.GetJobInt("pct_creature") ?? 0);
            public static bool CreatureMotifDrawn => (CanvasFlags & (CanvasFlags.Pom | CanvasFlags.Wing | CanvasFlags.Claw | CanvasFlags.Maw)) != 0;
            public static bool LandscapeMotifDrawn => CanvasFlags.HasFlag(CanvasFlags.Landscape);
            public static bool WeaponMotifDrawn => CanvasFlags.HasFlag(CanvasFlags.Weapon);
            public static bool MadeenPortraitReady => CreatureFlags.HasFlag(CreatureFlags.MadeenPortrait);
            public static bool MooglePortraitReady => CreatureFlags.HasFlag(CreatureFlags.MooglePortait);
            public static byte Paint => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 5);
            public static byte PalleteGauge => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
        }

        public static class RDM
        {
            public static byte WhiteMana => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
            public static byte BlackMana => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 100);
            public static byte ManaStacks => (byte)System.Math.Clamp(W?.GetJobInt("rdm_stacks") ?? 0, 0, 3);
        }

        public static class RPR
        {
            public static byte 灵魂值 => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
            public static byte 魂衣值 => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 100);
            public static byte 虚无魂 => (byte)System.Math.Clamp(W?.GetJobInt("rpr_lemure") ?? 0, 0, 5);
            public static byte 夜游魂 => (byte)System.Math.Clamp(W?.GetJobInt("rpr_void") ?? 0, 0, 5);
            public static ushort 夜游魂衣剩余时间 => (ushort)System.Math.Clamp(W?.GetJobTimerRemainMs("rpr_enshroud") ?? 0, 0, ushort.MaxValue);
        }

        public static class SAM
        {
            private static int Sen => W?.GetJobInt("sam_sen") ?? 0;
            public static bool HasYuki => (Sen & 1) != 0;
            public static bool HasMoon => (Sen & 2) != 0;
            public static bool HasHana => (Sen & 4) != 0;
            public static byte 剑气 => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
            public static byte 剑压 => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 3);
            public static int GetSenCount() => (HasYuki ? 1 : 0) + (HasMoon ? 1 : 0) + (HasHana ? 1 : 0);
        }

        public static class SMN
        {
            public static bool HasPet => true;
            public static bool IsBahamutReady => (W?.GetJobInt("smn_bahamut_ready", 1) ?? 1) != 0;
            public static bool IsPhoenixReady => (W?.GetJobInt("smn_phoenix_ready") ?? 0) != 0;
            public static bool IsIfritReady => (W?.GetJobInt("smn_ifrit_ready") ?? 0) != 0;
            public static bool IsTitanReady => (W?.GetJobInt("smn_titan_ready") ?? 0) != 0;
            public static bool IsGarudaReady => (W?.GetJobInt("smn_garuda_ready") ?? 0) != 0;
            public static bool IsIfritAttuned => (W?.GetJobInt("smn_attune_elem") ?? 0) == 1 && AttunementCount > 0;
            public static bool IsTitanAttuned => (W?.GetJobInt("smn_attune_elem") ?? 0) == 2 && AttunementCount > 0;
            public static bool IsGarudaAttuned => (W?.GetJobInt("smn_attune_elem") ?? 0) == 3 && AttunementCount > 0;
            public static byte AetherflowStacks => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 2);
            public static byte AttunementCount => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 4);
            public static ushort AttunementTimerRemaining => (ushort)System.Math.Clamp(W?.GetJobTimerRemainMs("smn_attune") ?? 0, 0, ushort.MaxValue);
            public static ushort SummonTimerRemaining => (ushort)System.Math.Clamp(W?.GetJobTimerRemainMs("smn_summon") ?? 0, 0, ushort.MaxValue);
        }

        public static class VPR
        {
            public static byte 灵力值 => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
            public static byte 飞蛇之魂层数 => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 3);
            public static byte 祖灵力档数 => (byte)System.Math.Clamp(W?.GetJobInt("vpr_anguine") ?? 0, 0, 5);
            public static DreadCombo 蛇剑连状态 => (DreadCombo)(W?.GetJobInt("vpr_dread") ?? 0);
            public static SerpentCombo 蛇尾术状态 => (SerpentCombo)(W?.GetJobInt("vpr_serpent") ?? 0);
        }

        public static class WHM
        {
            public static byte Lily => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 3);
            public static byte BloodLily => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 3);
            public static short LilyTimer => (short)System.Math.Clamp(W?.GetJobInt("whm_lily_ms") ?? 0, 0, 20_000);
        }

        public static class SGE
        {
            public static byte Addersgall => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 3);
            public static byte Addersting => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 3);
            public static bool Eukrasia => W?.HasSelfStatus(2606) ?? false;
            public static short AddersgallTimer => (short)System.Math.Clamp(W?.GetJobInt("sge_addersgall_ms") ?? 0, 0, 20_000);
        }

        public static class SCH
        {
            public static byte Aetherflow => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 3);
            public static byte AetherflowStack => Aetherflow;
            public static byte FairyGauge => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 100);
            public static short SeraphTimer => (short)System.Math.Clamp(W?.GetJobTimerRemainMs("sch_seraph") ?? 0, 0, short.MaxValue);
            public static bool HasPet => (W?.GetJobTimerRemainMs("sch_dissipation") ?? 0) <= 0;
            public static string DismissedFairy => HasPet ? "None" : "Eos";
        }

        public static class AST
        {
            public static string ActiveDraw => (W?.PrimaryGauge ?? 0) == 0 ? "Astral" : "Umbral";
            public static string DrawnCrownCard => (W?.GetJobInt("ast_minor") ?? 0) switch
            {
                1 => "Lord",
                2 => "Lady",
                _ => "None",
            };
            public static string GetCrownCardType() => DrawnCrownCard;
            public static string[] DrawnCards
            {
                get
                {
                    var w = W;
                    if (w == null) return Array.Empty<string>();
                    var list = new List<string>(3);
                    var c1 = w.GetJobInt("ast_card1");
                    if (c1 == 1) list.Add("Balance");
                    else if (c1 == 2) list.Add("Spear");
                    var c2 = w.GetJobInt("ast_card2");
                    if (c2 == 1) list.Add("Arrow");
                    else if (c2 == 2) list.Add("Bole");
                    var c3 = w.GetJobInt("ast_card3");
                    if (c3 == 1) list.Add("Spire");
                    else if (c3 == 2) list.Add("Ewer");
                    return list.ToArray();
                }
            }
            public static string[] GetCardsTypes() => DrawnCards;
        }

        public static class BRD
        {
            public static byte SoulVoice => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 100);
            public static byte Repertoire => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 4);
            public static int SongTimer => (int)System.Math.Clamp(W?.GetJobTimerRemainMs("brd_song_timer") ?? 0, 0, 60_000);
            public static byte CodaCount => (byte)System.Math.Clamp(W?.GetJobInt("brd_codas") ?? 0, 0, 3);
        }

        public static class BLM
        {
            public static byte PolyglotStacks => (byte)System.Math.Clamp(W?.PrimaryGauge ?? 0, 0, 3);
            public static byte AstralSoulStacks => (byte)System.Math.Clamp(W?.SecondaryGauge ?? 0, 0, 6);
            public static int Element => W?.GetJobInt("blm_element") ?? 0;
            public static byte AstralFireStacks => (byte)System.Math.Max(0, Element);
            public static byte UmbralIceStacks => (byte)System.Math.Max(0, -Element);
            public static byte UmbralHearts => (byte)System.Math.Clamp(W?.GetJobInt("blm_hearts") ?? 0, 0, 3);
            public static bool IsParadoxActive => (W?.GetJobInt("blm_paradox") ?? 0) != 0;
            public static short EnochianTimer => (short)System.Math.Clamp(30_000 - (W?.GetJobInt("blm_poly_ms") ?? 0), 0, 30_000);
        }
    }
}

namespace PromeRotation.LogSystem
{
    public class LogSystemEvent
    {
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public sealed class LogSystemActionEffectEvent : LogSystemEvent
    {
        public uint ActionId { get; set; }
        public uint GlobalSequence { get; set; }
        public ulong SourceId { get; set; }
        public ulong TargetId { get; set; }
    }

    public sealed class LogSystemCastStartEvent : LogSystemEvent
    {
        public ushort ActionId { get; set; }
        public ulong SourceId { get; set; }
        public ulong TargetId { get; set; }
    }

    public sealed class LogSystemCancelCastEvent : LogSystemEvent
    {
        public uint ActionId { get; set; }
        public ulong SourceId { get; set; }
    }

    public sealed class LogSystemInterruptCastEvent : LogSystemEvent
    {
        public uint ActionId { get; set; }
        public ulong SourceId { get; set; }
    }

    public sealed class LogSystemStatusAddEvent : LogSystemEvent
    {
        public uint StatusId { get; set; }
        public float Duration { get; set; }
        public bool IsRefresh { get; set; }
        public ulong SourceId { get; set; }
        public ulong TargetId { get; set; }
    }

    public sealed class LogSystemStatusRemoveEvent : LogSystemEvent
    {
        public uint StatusId { get; set; }
        public float Duration { get; set; }
        public ulong SourceId { get; set; }
        public ulong TargetId { get; set; }
    }

    public interface ILogSystemEventSource
    {
        IDisposable Subscribe(Action<LogSystemEvent> handler);
        IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : LogSystemEvent;
    }

    public sealed class LogSystemService : IDisposable
    {
        public ILogSystemEventSource Events { get; } = new SimLogSystemEventSource();
        public void Dispose() { }
    }

    internal sealed class SimLogSystemEventSource : ILogSystemEventSource
    {
        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new();
            public void Dispose() { }
        }

        public IDisposable Subscribe(Action<LogSystemEvent> handler) => EmptyDisposable.Instance;

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler) where TEvent : LogSystemEvent
        {
            if (handler == null) return EmptyDisposable.Instance;
            if (typeof(TEvent) == typeof(LogSystemActionEffectEvent))
                return Hosting.PromeEventBus.OnActionEffect(this, ev => handler((TEvent)(object)ev));
            if (typeof(TEvent) == typeof(LogSystemCastStartEvent))
                return Hosting.PromeEventBus.OnStartCast(this, ev => handler((TEvent)(object)ev));
            if (typeof(TEvent) == typeof(LogSystemCancelCastEvent))
                return Hosting.PromeEventBus.OnCancelCast(this, ev => handler((TEvent)(object)ev));
            if (typeof(TEvent) == typeof(LogSystemInterruptCastEvent))
                return Hosting.PromeEventBus.OnInterruptCast(this, ev => handler((TEvent)(object)ev));
            if (typeof(TEvent) == typeof(LogSystemStatusAddEvent))
                return Hosting.PromeEventBus.OnStatusAdd(this, ev => handler((TEvent)(object)ev));
            if (typeof(TEvent) == typeof(LogSystemStatusRemoveEvent))
                return Hosting.PromeEventBus.OnStatusRemove(this, ev => handler((TEvent)(object)ev));
            return EmptyDisposable.Instance;
        }
    }
}

namespace PromeRotation.Hosting
{
    public static class PromeEventBus
    {
        private sealed class Unsub(Action undo) : IDisposable
        {
            private bool _done;
            public void Dispose() { if (_done) return; _done = true; undo(); }
        }

        public static IDisposable OnActionEffect(object owner, Action<LogSystem.LogSystemActionEffectEvent> handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.ActionEffectHandlers.Add(handler);
            return new Unsub(() => ctx.ActionEffectHandlers.Remove(handler));
        }

        public static IDisposable OnStartCast(object owner, Action<LogSystem.LogSystemCastStartEvent> handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.CastStartHandlers.Add(handler);
            return new Unsub(() => ctx.CastStartHandlers.Remove(handler));
        }

        public static IDisposable OnCancelCast(object owner, Action<LogSystem.LogSystemCancelCastEvent> handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.CancelCastHandlers.Add(handler);
            return new Unsub(() => ctx.CancelCastHandlers.Remove(handler));
        }

        public static IDisposable OnInterruptCast(object owner, Action<LogSystem.LogSystemInterruptCastEvent> handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.InterruptCastHandlers.Add(handler);
            return new Unsub(() => ctx.InterruptCastHandlers.Remove(handler));
        }

        public static IDisposable OnStatusAdd(object owner, Action<LogSystem.LogSystemStatusAddEvent> handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.StatusAddHandlers.Add(handler);
            return new Unsub(() => ctx.StatusAddHandlers.Remove(handler));
        }

        public static IDisposable OnStatusRemove(object owner, Action<LogSystem.LogSystemStatusRemoveEvent> handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.StatusRemoveHandlers.Add(handler);
            return new Unsub(() => ctx.StatusRemoveHandlers.Remove(handler));
        }

        public static IDisposable OnCountdownStarted(object owner, Action handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.CountdownHandlers.Add(handler);
            return new Unsub(() => ctx.CountdownHandlers.Remove(handler));
        }

        public static IDisposable OnPlayerDied(object owner, Action handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.PlayerDiedHandlers.Add(handler);
            return new Unsub(() => ctx.PlayerDiedHandlers.Remove(handler));
        }

        public static IDisposable OnPlayerRevived(object owner, Action handler)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return new Unsub(() => { });
            ctx.PlayerRevivedHandlers.Add(handler);
            return new Unsub(() => ctx.PlayerRevivedHandlers.Remove(handler));
        }

        public static void DispatchActionEffect(SimHostContext ctx, uint actionId, uint seq)
        {
            if (ctx.ActionEffectHandlers.Count == 0) return;
            var ev = new LogSystem.LogSystemActionEffectEvent { ActionId = actionId, GlobalSequence = seq, SourceId = 1ul, TargetId = 2ul };
            foreach (var h in ctx.ActionEffectHandlers.ToArray())
            {
                try { h(ev); } catch { }
            }
        }
    }
}

namespace PromeRotation.Managers
{
    public enum SyncMode
    {
        None = 0,
        Camera = 1,
        Align = 2,
        Angle = 3,
    }

    public struct SolverStatus
    {
        public string Name;
        public bool Success;
        public string Message;
    }

    public static class ActionQueueManager
    {
        public static void ClearAllQueues()
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return;
            ctx.GcdQueue.Clear();
            ctx.OffGcdQueue.Clear();
            ctx.AlwaysQueue.Clear();
        }

        public static void Enqueue(PAction action, bool highPriority = false)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null || action == null) return;
            if (action.Type == ActionType.Gcd) ctx.GcdQueue.Enqueue(action);
            else if (action.Type == ActionType.Always) ctx.AlwaysQueue.Enqueue(action);
            else ctx.OffGcdQueue.Enqueue(action);
        }

        public static void Enqueue(List<PAction> actions, bool highPriority = false)
        {
            if (actions == null) return;
            foreach (var a in actions) Enqueue(a, highPriority);
        }

        public static void EnqueueOffGcdList(List<PAction> actions, bool highPriority = false)
        {
            if (actions == null) return;
            foreach (var a in actions) Enqueue(a, highPriority);
        }

        public static bool HasActionsInAlwaysQueue() => SimHostScope.Current?.AlwaysQueue.Count > 0;
        public static bool HasActionsInGcdQueue() => SimHostScope.Current?.GcdQueue.Count > 0;
        public static bool HasActionsInOffGcdQueue() => SimHostScope.Current?.OffGcdQueue.Count > 0;
        public static bool HasActionsInQueue() => HasActionsInAlwaysQueue() || HasActionsInGcdQueue() || HasActionsInOffGcdQueue();
        public static bool HasHighPriorityAction() => HasActionsInQueue();

        public static Dictionary<string, List<string>> GetQueueStatus() => new();
    }

    public static class CameraSyncManager
    {
        public static SyncMode CurrentMode => SyncMode.None;
        public static void SetAngle(float angle, int durationMs) { }
        public static void StopAngle() { }
        public static void ToggleAlignSync() { }
        public static void ToggleCameraSync() { }
    }

    public static class MoveManager
    {
        public static bool IsLocalPlayerMoving => false;
    }

    public static class RotationManager
    {
        public static List<SolverStatus> AlwaysSolverStatus { get; } = new();
        public static List<SolverStatus> GcdSolverStatus { get; } = new();
        public static List<SolverStatus> OffGcdSolverStatus { get; } = new();

        public static Rotation.IRotation? GetCurrentRotation() => SimHostScope.Current?.CurrentRotation;

        public static IReadOnlyDictionary<string, Type> GetOpenersByJob(int jobId)
            => new Dictionary<string, Type>();
    }
}

namespace PromeRotation.PureTimeline
{
    public static class PtlManager
    {
        public static string? CurrentOpener => null;
    }
}

namespace PromeRotation.PureTimeline.Runtime
{
    public interface IPtlEntryContext
    {
        Timeline.Core.TimelineRuntime? Runtime { get; }
    }
}

namespace PromeRotation.Timeline
{
    public static class TimelineManager
    {
        public static Core.TimelineMetadata? CurrentMeta => null;
    }
}

namespace PromeRotation.Timeline.Core
{
    public readonly record struct RotationNodeContext(uint JobId, string Author);

    public sealed class NodeParamInfo
    {
        public string FieldName { get; }
        public NodeParamInfo(string fieldName, string displayName, string type, string defaultValue, (string, string)[]? options = null)
        {
            FieldName = fieldName;
        }
    }

    public sealed class ActionDto
    {
        public string Type { get; set; } = string.Empty;
        public Dictionary<string, string> Params { get; set; } = new();
    }

    public sealed class ConditionDto
    {
        public string Type { get; set; } = string.Empty;
        public Dictionary<string, string> Params { get; set; } = new();
    }

    public interface IJobNodeDescriptor
    {
        string NodeDisplayName { get; }
        NodeParamInfo[] Params { get; }
        string GetParam(string key);
        void SetParam(string key, string value);
    }

    public interface IAction
    {
        void Execute();
    }

    public interface ICondition
    {
        bool EvaluateImmediate();
        bool EvaluateWait();
    }

    public interface IImmediateCondition : ICondition { }

    public interface ISerializableAction : IAction
    {
        ActionDto ToDto();
    }

    public interface ISerializableCondition : ICondition
    {
        ConditionDto ToDto();
    }

    public interface IRuntimeContextAware
    {
        object? RuntimeContext { get; set; }
    }

    public interface IJobNodeProvider
    {
        void RegisterNodes(RotationNodeContext context);
        IReadOnlyList<(string, string, Func<ICondition>)> GetConditionDescriptors();
        IReadOnlyList<(string, string, Func<IAction>)> GetActionDescriptors();
    }

    public static class ActionFactory
    {
        public static void Register(RotationNodeContext context, string type, Func<ActionDto, IAction> factory) { }
    }

    public static class ConditionFactory
    {
        public static void Register(RotationNodeContext context, string type, Func<ConditionDto, ICondition> factory) { }
    }

    public sealed class SharedBlackboard
    {
        public Dictionary<string, bool> Bools { get; } = new();
        public Dictionary<string, string> Strings { get; } = new();
    }

    public sealed class TimelineMetadata
    {
        public string? Opener { get; set; }
    }

    public sealed class TimelineRuntime
    {
        public SharedBlackboard Blackboard { get; } = new();
    }

    public sealed class TimelineEngine
    {
        public static TimelineEngine Instance { get; } = new();
        public TimelineRuntime? CurrentRuntime => null;
    }
}

namespace PromeRotation.UI.HotKey
{
    public interface IHotkeyLogic
    {
        bool IsActive();
        void OnClick();
    }

    public sealed class ExecuteLogic(Action action) : IHotkeyLogic
    {
        public bool IsActive() => false;
        public void OnClick() => action?.Invoke();
    }

    public sealed class ToggleLogic(Func<bool> getter, Action toggle) : IHotkeyLogic
    {
        public bool IsActive() => getter?.Invoke() ?? false;
        public void OnClick() => toggle?.Invoke();
    }

    public sealed class HotkeyPanel
    {
        public HotkeyPanel(int cols, float width, float height, string name) { }
        public void AddHotkey(string label, PAction action) { }
        public void AddHotkey(string label, IHotkeyLogic logic, uint iconId, string tooltip = "") { }
    }

    public sealed class HotkeyManager
    {
        public static HotkeyManager Instance { get; } = new();
        public void AddHotkeyPanel(HotkeyPanel panel) { }
    }
}

namespace PromeRotation.Updaters
{
    public static class ActionUpdater
    {
        public static bool HasActiveCommand() => false;
        public static bool HasLockedGcdAction() => false;
        public static void Reset() { }
        public static void UseAction(PAction action) => Managers.ActionQueueManager.Enqueue(action);
    }
}
