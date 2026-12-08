using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using PromeSim.Core.Engine;
using PromeSim.HostShim;

namespace PromeRotation.Data
{
    public enum ActionType
    {
        Gcd,
        OffGcd,
        Always,
        Item,
        LimitBreak,
        DutyAction,
    }

    public enum ActionTargetType
    {
        Self,
        Target,
        TargetOfTarget,
        FocusTarget,
        MouseOver,
        LowestHealthPartyMember,
        PartyMember2,
        PartyMember3,
        PartyMember4,
        PartyMember5,
        PartyMember6,
        PartyMember7,
        PartyMember8,
    }

    public class PAction(uint actionId, ActionType type, ActionTargetType target)
    {
        public readonly uint ActionId = actionId;
        public readonly ActionTargetType Target = target;
        public readonly ActionType Type = type;
        public bool RequiresVerification { get; set; }
        public int MaxVerificationRetries { get; set; } = 3;
        public int MinGcdElapsedForWeaveMs { get; set; }
        public uint NetworkTid { get; set; }
        public bool BypassOffGcdWindow { get; set; }
        public bool AllowWhilePlayerOccupied { get; set; }
        public Func<bool>? ExecutionGuard { get; set; }
        public bool IsLocationAction { get; set; }
        public Vector3 Position { get; set; } = Vector3.Zero;
    }

    public enum AcrState
    {
        Off = 0,
        Hold = 1,
        On = 2,
    }

    public enum Positional
    {
        None = 0,
        Front = 1,
        Rear = 2,
        Flank = 3,
    }

    public sealed class PromeSettings
    {
        public static PromeSettings Instance { get; } = new();

        private readonly Dictionary<string, bool> _fallbackQuickToggles = new(StringComparer.Ordinal);

        public HackSettings Hacks { get; } = new();
        public AcrState EnableAcr { get; set; } = AcrState.On;
        public bool AutoPull { get; set; }

        public Dictionary<string, bool> QuickToggles
        {
            get => SimHostScope.Current?.World.QtStates ?? _fallbackQuickToggles;
            set
            {
                var ctx = SimHostScope.Current;
                if (ctx == null) return;
                ctx.World.QtStates.Clear();
                if (value != null)
                {
                    foreach (var kv in value)
                        ctx.World.QtStates[kv.Key] = kv.Value;
                }
            }
        }

        public HashSet<string> HiddenQts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool OpenerHasBeenExecuted
        {
            get => SimHostScope.Current?.World.OpenerHasBeenExecuted ?? false;
            set
            {
                if (SimHostScope.Current != null)
                    SimHostScope.Current.World.OpenerHasBeenExecuted = value;
            }
        }

        public bool GetQt(string key)
        {
            var ctx = SimHostScope.Current;
            return ctx != null && ctx.World.QtStates.TryGetValue(key, out var val) && val;
        }

        public void SetQt(string key, bool value)
        {
            var ctx = SimHostScope.Current;
            if (ctx != null)
                ctx.World.QtStates[key] = value;
        }

        public void AddQt(string key, bool defaultValue)
        {
            var ctx = SimHostScope.Current;
            if (ctx != null)
                ctx.World.QtStates.TryAdd(key, defaultValue);
        }

        public void ClearQts()
        {
            QuickToggles.Clear();
            HiddenQts.Clear();
        }

        public static bool HasAttackableTarget()
            => Core.Core.Target is { IsTargetable: true, IsDead: false };

        public bool ShouldExecuteAcr() => EnableAcr == AcrState.On;
    }

    public static class PromeBattleData
    {
        private static readonly IReadOnlySet<uint> EmptyUintSet = new HashSet<uint>();
        private static readonly IReadOnlyDictionary<uint, IReadOnlySet<uint>> EmptyForcedDict = new Dictionary<uint, IReadOnlySet<uint>>();

        public static IReadOnlySet<uint> AoeActions => EmptyUintSet;
        public static IReadOnlySet<uint> TankDeathActions => EmptyUintSet;
        public static IReadOnlySet<uint> InvincibilityStatuses => EmptyUintSet;
        public static IReadOnlySet<uint> ImmobilizingStatuses => EmptyUintSet;
        public static IReadOnlySet<uint> ActionProhibitedStatuses => EmptyUintSet;
        public static IReadOnlySet<uint> StopCastingStatus => EmptyUintSet;
        public static IReadOnlySet<uint> StopMoveStatus => EmptyUintSet;
        public static IReadOnlySet<uint> MagicReflectStatuses => EmptyUintSet;
        public static IReadOnlySet<uint> PhysicalReflectStatuses => EmptyUintSet;
        public static IReadOnlyDictionary<uint, IReadOnlySet<uint>> ForcedTargetStatuses => EmptyForcedDict;
        public static IReadOnlySet<uint> ForcedTargetStatusValues => EmptyUintSet;
    }

    public sealed class HackSettings
    {
        public bool IncreaseAttackRange { get; set; }
        public float GcdQueueWindowSeconds { get; set; } = 0.29f;
        public bool NoActionMoveEnabled { get; set; }
    }
}

namespace PromeRotation.Resolvers
{
    public struct CheckResult(bool success, string message)
    {
        public bool Success = success;
        public string Message = message;
    }

    public interface IDecisionResolver
    {
        CheckResult Check();
        Data.PAction GetAction();
    }
}

namespace PromeRotation.Rotation
{
    public sealed class CountDownHandler
    {
        public List<(int Time, Func<Data.PAction> ActionFactory)> ScheduledActions { get; } = new();

        public void AddAction(int timeRemainingMs, Func<Data.PAction> actionFactory)
            => ScheduledActions.Add((timeRemainingMs, actionFactory));

        public void AddAction(int timeRemainingMs, Data.PAction action)
            => ScheduledActions.Add((timeRemainingMs, () => action));
    }

    public interface IOpener
    {
        string OpenerName { get; }
        void InitializeCountdown(CountDownHandler countdownHandler);
        List<Data.PAction> InCombatSequence { get; }
    }
}

namespace PromeRotation.Core
{
    public static class Core
    {
        private static readonly SimActorChara PlayerActor = new(isPlayer: true);
        private static readonly SimActorChara TargetActor = new(isPlayer: false);

        public static IBattleChara? Me => SimHostScope.Current == null ? null : PlayerActor;
        public static IBattleChara? Target => SimHostScope.Current is { World.IsBossTargetable: true } ? TargetActor : null;
        public static void SetTarget(IBattleChara? target) { }
    }

    public static class GameData
    {
        public static bool IsInCombat() => SimHostScope.Current?.World.InCombat ?? false;
        public static bool IsTargetInCombat() => IsInCombat();
        public static bool IsInBossRoom() => true;
        public static bool IsBoundByDuty => true;
        public static uint TerritoryId => 1000u;
        public static float GetCountdown() => SimHostScope.Current is { World.NowMs: < 0 } ctx ? -ctx.World.NowMs / 1000f : 0f;
        public static bool TryGetCountdown(out float countdown)
        {
            countdown = GetCountdown();
            return countdown > 0f;
        }
        public static bool IsPlayerOccupied() => false;
        public static bool IsInPvPArea() => false;
        public static uint GetBestPotionId() => SimHostScope.Current?.World.BestPotionItemId ?? 0;
        public static float GetCurrentAttackRange(float range) => range;
        public static float GetCurrentMeleeRange() => 3.0f;
        public static uint Weather => 0u;
        public static bool WillMove { get; set; }
        public static bool TpMove { get; set; }
        public static bool IsIn120() => SimHostScope.Current?.World.IsInRaidBuffWindow() ?? false;
        public static bool IsInPure120() => SimHostScope.Current?.World.IsInRaidBuffWindow() ?? false;
        public static bool SetTarget(IBattleChara? target) => true;
        public static bool HasEnemyCastingActionInRange(IReadOnlySet<uint> actionIds, float range = 30f, int minRemainMs = 0) => false;
    }
}

namespace PromeRotation.Helpers
{
    public static class ActionHelper
    {
        public static float GetGcdTotal() => (SimHostScope.Current?.World.BaseGcdMs ?? 2500) / 1000f;
        public static float GetGcdElapsed() => (SimHostScope.Current?.World.GcdElapsedMs ?? 0) / 1000f;
        public static float GetGcdRemain() => (SimHostScope.Current?.World.GcdRemainMs ?? 0) / 1000f;
        public static bool GetGcdIsActive() => SimHostScope.Current?.World.IsGcdActive ?? false;
        public static float GetAnimationLock() => (SimHostScope.Current?.World.AnimationLockRemainMs ?? 0) / 1000f;

        public static uint GetLastComboID()
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 0;
            return ctx.World.NowMs < ctx.World.ComboExpiresAtMs ? ctx.World.LastComboActionId : 0;
        }

        public static float GetComboLeftTime()
        {
            var ctx = SimHostScope.Current;
            if (ctx == null || ctx.World.NowMs >= ctx.World.ComboExpiresAtMs) return 0f;
            return (ctx.World.ComboExpiresAtMs - ctx.World.NowMs) / 1000f;
        }

        public static uint GetAdjustedActionId(uint actionId)
        {
            var ctx = SimHostScope.Current;
            return ctx == null ? actionId : ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
        }

        public static bool IsActionAvailableByLevelAndQuest(uint actionId)
        {
            var ctx = SimHostScope.Current;
            return ctx != null && ctx.JobModule.IsActionUnlocked(ctx.World, actionId);
        }

        public static bool IsActionLevelEnough(uint actionId) => IsActionAvailableByLevelAndQuest(actionId);
        public static bool IsActionQuestUnlocked(uint actionId) => IsActionAvailableByLevelAndQuest(actionId);
        public static bool IsUnlocked(uint actionId) => IsActionAvailableByLevelAndQuest(actionId);

        public static bool CanCast(uint actionId, IBattleChara? target)
        {
            var ctx = SimHostScope.Current;
            return ctx != null && target is { IsTargetable: true, IsDead: false } && ctx.JobModule.CanExecute(ctx.World, actionId, out _);
        }

        public static bool TryGetActionCooldown(uint actionId, out float cooldown)
        {
            cooldown = GetActionCooldown(actionId);
            return SimHostScope.Current != null;
        }

        public static bool IsActionRecharging(float cooldown, float availableCharges, int maxCharges)
        {
            if (!float.IsFinite(cooldown) || cooldown <= 0.05f)
                return false;
            maxCharges = System.Math.Max(1, maxCharges);
            return maxCharges == 1 || availableCharges < maxCharges - 0.01f;
        }

        public static void UseActionLocation(uint actionId, ulong targetId, Vector3 position)
        {
            var ctx = SimHostScope.Current;
            if (ctx != null)
                ctx.World.LastUsedAtMs[actionId] = ctx.World.NowMs;
        }

        public static Vector3 GetCursorPosition() => Vector3.Zero;
        public static void SetAnimetionLock() { }

        public static float GetActionCooldown(uint actionId)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 0f;

            // 爆发药道具 ID (> 1_000_000 或未在技能规则中) 走爆发药冷却
            if (actionId == ctx.World.BestPotionItemId || actionId >= 1_000_000)
            {
                return System.Math.Max(0, ctx.World.PotionReadyAtMs - ctx.World.NowMs) / 1000f;
            }

            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            if (rule == null) return 0f;
            if (rule.IsGcd && rule.CooldownGroup == SimWorld.GcdCooldownGroup)
                return ctx.World.GcdRemainMs / 1000f;

            var maxChg = ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, resolved);
            var cd = ctx.World.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
            // PromeRotation 实机 ActionHelper.GetActionCooldown 返回满充能剩余时间 (RecastDetail.Total - Elapsed)，
            // 单层技能等价于剩余冷却，多层充能技能供 ACR 按 maxCharges - cd / recast 计算当前层数。
            var cdRemainMs = System.Math.Max(0, cd.FullRechargeAtMs - ctx.World.NowMs);
            if (rule.IsGcd && maxChg <= 1)
                cdRemainMs = System.Math.Max(cdRemainMs, ctx.World.GcdRemainMs);
            return cdRemainMs / 1000f;
        }

        public static float GetActionCharges(uint actionId)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 0f;
            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            if (rule == null) return 0f;
            if (rule.IsGcd && rule.CooldownGroup == SimWorld.GcdCooldownGroup)
                return ctx.World.GcdRemainMs <= 0 ? 1f : 0f;
            var maxChg = ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, resolved);
            var cd = ctx.World.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
            return (float)cd.GetCurrentCharges(ctx.World.NowMs);
        }

        public static float GetActionRecastTimeElapsed(uint actionId)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 0f;
            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            if (rule == null) return 0f;
            if (rule.IsGcd && rule.CooldownGroup == SimWorld.GcdCooldownGroup)
                return ctx.World.GcdElapsedMs / 1000f;
            var maxChg = ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, resolved);
            var cd = ctx.World.GetCooldownGroup(rule.CooldownGroup, rule.BaseRecastMs, maxChg);
            return cd.GetRecastElapsedMs(ctx.World.NowMs) / 1000f;
        }

        public static int GetMaxCharges(uint actionId)
        {
            var ctx = SimHostScope.Current;
            return ctx == null ? 1 : ctx.JobModule.ResolveEffectiveMaxCharges(ctx.World, actionId);
        }

        public static bool IsReady(uint actionId)
        {
            var resolved = GetAdjustedActionId(actionId);
            return resolved != 0 && IsActionAvailableByLevelAndQuest(resolved) && GetActionCharges(resolved) >= 1f;
        }

        public static bool RecentlyUsed(uint actionId, int milliseconds)
        {
            var ctx = SimHostScope.Current;
            return ctx != null && ctx.World.RecentlyUsed(actionId, milliseconds);
        }

        public static float GetCastTimeTotal()
        {
            var ctx = SimHostScope.Current;
            if (ctx == null || !ctx.World.IsCasting) return 0f;
            return System.Math.Max(0, ctx.World.CastEndMs - ctx.World.CastStartMs) / 1000f;
        }

        public static float GetCastTimeElapsed()
        {
            var ctx = SimHostScope.Current;
            if (ctx == null || !ctx.World.IsCasting) return 0f;
            return System.Math.Max(0, ctx.World.NowMs - ctx.World.CastStartMs) / 1000f;
        }

        public static float GetCastTimeRemain()
        {
            var ctx = SimHostScope.Current;
            if (ctx == null || !ctx.World.IsCasting) return 0f;
            return System.Math.Max(0, ctx.World.CastEndMs - ctx.World.NowMs) / 1000f;
        }

        public static float GetItemCooldown(uint itemId)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 0f;
            return System.Math.Max(0, ctx.World.PotionReadyAtMs - ctx.World.NowMs) / 1000f;
        }

        public static bool IsItemOnCooldown(uint itemId) => GetItemCooldown(itemId) > 0f;

        public static float GetActionRecastTime(uint actionId)
        {
            var ctx = SimHostScope.Current;
            if (ctx == null) return 2.5f;
            var resolved = ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId);
            var rule = ctx.World.Rules.GetAction(resolved);
            if (rule == null) return 2.5f;
            if (rule.IsGcd && rule.CooldownGroup == SimWorld.GcdCooldownGroup)
                return ctx.World.BaseGcdMs / 1000f;
            if (ctx.World.Cooldowns.TryGetValue(rule.CooldownGroup, out var existingCd) && existingCd.RecastPerChargeMs > 0)
                return existingCd.RecastPerChargeMs / 1000f;
            return rule.BaseRecastMs / 1000f;
        }

        public static bool IsActionHighlighted(uint actionId)
        {
            var ctx = SimHostScope.Current;
            return ctx != null && ctx.JobModule.IsActionHighlighted(ctx.World, actionId);
        }

        public static void RecordAction(uint actionId) { }

        public static Data.ActionType ResolveActionType(uint actionId)
            => TryResolveActionType(actionId, out var t) ? t : Data.ActionType.Gcd;

        public static bool TryResolveActionType(uint actionId, out Data.ActionType actionType)
        {
            var ctx = SimHostScope.Current;
            if (ctx != null && (actionId == ctx.World.BestPotionItemId || actionId >= 1_000_000))
            {
                actionType = Data.ActionType.Item;
                return true;
            }
            var rule = ctx?.World.Rules.GetAction(ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId));
            if (rule != null)
            {
                actionType = rule.IsGcd ? Data.ActionType.Gcd : Data.ActionType.OffGcd;
                return true;
            }
            actionType = Data.ActionType.Gcd;
            return false;
        }

        public static bool TryResolveActionTargetType(uint actionId, out Data.ActionTargetType targetType)
        {
            targetType = Data.ActionTargetType.Target;
            return true;
        }

        public static bool TryGetActionRange(uint actionId, out float range)
        {
            var ctx = SimHostScope.Current;
            var rule = ctx?.World.Rules.GetAction(ctx.JobModule.ResolveAdjustedActionId(ctx.World, actionId));
            if (rule != null)
            {
                range = rule.Range;
                return true;
            }
            range = 3f;
            return false;
        }
    }

    public static partial class JobGaugeHelper
    {
        public static class WAR
        {
            public static byte Beast => (byte)System.Math.Clamp(SimHostScope.Current?.World.PrimaryGauge ?? 0, 0, 100);
        }

        public static class DRK
        {
            public static byte Blood => (byte)System.Math.Clamp(SimHostScope.Current?.World.PrimaryGauge ?? 0, 0, 100);
            public static float DarksideTimeRemaining => (SimHostScope.Current?.World.DarksideRemainMs ?? 0) / 1000f;
            public static float ShadowTimeRemaining => (SimHostScope.Current?.World.ShadowRemainMs ?? 0) / 1000f;
            public static bool HasDarkArts => SimHostScope.Current?.World.HasDarkArts ?? false;
            public static Dalamud.Game.ClientState.JobGauge.Enums.DeliriumStep DeliriumComboStep
                => (SimHostScope.Current?.World.JobComboStage ?? 0) switch
                {
                    1 => Dalamud.Game.ClientState.JobGauge.Enums.DeliriumStep.Comeuppance,
                    2 => Dalamud.Game.ClientState.JobGauge.Enums.DeliriumStep.Torcleaver,
                    _ => Dalamud.Game.ClientState.JobGauge.Enums.DeliriumStep.ScarletDelirium,
                };
        }

        public static class PLD
        {
            public static byte Oath => (byte)System.Math.Clamp(SimHostScope.Current?.World.PrimaryGauge ?? 0, 0, 100);
        }
    }
}

namespace PromeRotation.Extensions
{
    public static class BattleCharaExtensions
    {
        public static bool HasStatus(this IBattleChara chara, uint statusId)
        {
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return true;
            return false;
        }

        public static int GetStatusStackCount(this IBattleChara chara, uint statusId)
        {
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return st.Param;
            return 0;
        }

        public static float GetStatusLeftTime(this IBattleChara chara, uint statusId)
        {
            foreach (var st in chara.StatusList)
                if (st.StatusId == statusId) return st.RemainingTime;
            return 0f;
        }

        public static bool CanUseAttackActionOn(this IBattleChara? chara)
            => chara is { IsTargetable: true, IsDead: false };

        public static float DistanceToMe(this IBattleChara? chara)
            => chara == null ? 999f : SimHostScope.Current?.World.Encounter.TargetDistanceMeters ?? 0f;

        public static bool IsPlayer(this IBattleChara? chara)
            => chara is { EntityId: 1u };
    }

    public static class PActionExtensions
    {
        public static Data.PAction WithWeaveDelay(this Data.PAction action, int delayMs)
        {
            action.MinGcdElapsedForWeaveMs = delayMs;
            return action;
        }
    }

    public static class SkillExtensions
    {
        public static float GetActionCooldown(this uint actionId) => Helpers.ActionHelper.GetActionCooldown(actionId);
        public static float GetActionRecastTime(this uint actionId) => Helpers.ActionHelper.GetActionRecastTime(actionId);
        public static uint GetAdjustedActionId(this uint actionId) => Helpers.ActionHelper.GetAdjustedActionId(actionId);
        public static float GetActionCharges(this uint actionId) => Helpers.ActionHelper.GetActionCharges(actionId);
        public static float GetActionRecastTimeElapsed(this uint actionId) => Helpers.ActionHelper.GetActionRecastTimeElapsed(actionId);
        public static bool IsActionAvailableByLevelAndQuest(this uint actionId) => Helpers.ActionHelper.IsActionAvailableByLevelAndQuest(actionId);
        public static bool IsUnlocked(this uint actionId) => Helpers.ActionHelper.IsUnlocked(actionId);
        public static bool IsActionHighlighted(this uint actionId) => Helpers.ActionHelper.IsActionHighlighted(actionId);
    }
}

namespace PromeRotation.Managers
{
    public static class EngageManager
    {
        public static double GetBattleTime() => (SimHostScope.Current?.World.NowMs ?? 0) / 1000.0;
    }
}

namespace PromeRotation.Timeline.Core
{
    public enum TimelineRole
    {
        None = 0,
        MT = 1,
        ST = 2,
    }

    public static class TimelineRoleManager
    {
        public static TimelineRole CurrentRole => TimelineRole.MT;
    }
}
