using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Codes.Command;
using Combat;
using Managers;
using UnityEngine;

namespace Entities
{
    public partial class Unit
    {
        private readonly List<CommandActionData> _commands = new();
        private readonly Dictionary<int, NormalCode> _commandCodes = new();
        private readonly Dictionary<int, int> _commandCharges = new();
        public int SpellSlotsMax { get; private set; }
        public int SpellSlotsRemaining { get; private set; }
        private int _shortRestSlotRecovery;
        public int ShortRestSpellSlotRecovery => Mathf.Max(0, _shortRestSlotRecovery +
            CombatEffects().Sum(effect => effect.ShortRestSpellSlotRecoveryBonus(this)) +
            ActivePassiveCodesResolved().Sum(code => code.ShortRestSpellSlotRecoveryBonus()));
        public string SpellSlotDisplay => SpellSlotsMax > 0 ? $" · 주문 슬롯 {SpellSlotsRemaining}/{SpellSlotsMax}" : "";
        public void RecoverSpellSlots(bool longRest) => SpellSlotsRemaining = longRest ? SpellSlotsMax :
            Mathf.Min(SpellSlotsMax, SpellSlotsRemaining + ShortRestSpellSlotRecovery);
        private NormalCode _normalBeforeCommand;
        private Unit _commandTarget;
        private int _commandActionId = -1;
        private bool _commandRunning;
        private List<CommandAutoRule> _commandRules;
        public IReadOnlyList<CommandActionData> CommandActions => _commands;
        public int StrongestCommandShieldAmount => _commandCodes.Values.Where(c => c != null).Select(c => c.BaseShieldAmount).DefaultIfEmpty(0).Max();
        private CommandActionData _commandUltimate;
        public CommandActionData CommandUltimate => _commandUltimate ?? LegacyAction(ActiveUltimateCode, true);
        public CommandActionData ExecutingCommand { get; private set; }
        public IReadOnlyList<Unit> CurrentCommandTargets => ExecutingCommand == null ? new List<Unit>() :
            SelectedCommandTargets(ExecutingCommand, _commandTarget);

        private void InitializeCommands(UnitData data)
        {
            ResetClasses(data);
            _commands.Clear(); _commandCodes.Clear(); _commandCharges.Clear();
            SpellSlotsMax = Mathf.Max(0, data?.spellSlotsMax ?? 0); SpellSlotsRemaining = SpellSlotsMax;
            _shortRestSlotRecovery = Mathf.Max(0, data?.shortRestSlotRecovery ?? 1);
            _timedShields.Clear();
            _normalBeforeCommand = null; ExecutingCommand = null; _commandTarget = null;
            _commandUltimate = data?.ultimateSkillId > 0 ? CommandSkillCatalog.Find(data.ultimateSkillId, "Ultimate") :
                CommandSkillCatalog.Resolve(data?.ultimateAction, "Ultimate");
            _commandRules = data?.autoRules;
            if (data == null) return;
            if (HasClasses) { LoadClasses(data, null); return; }
            _commands.AddRange(data.skillIds?.Count > 0 ? data.skillIds.Select(id => CommandSkillCatalog.Find(id)) :
                data.actions?.Count > 0 ? data.actions.Select(a => CommandSkillCatalog.Resolve(a)) : new List<CommandActionData> { LegacyAction(NormalCode, false) });
            foreach (var action in _commands)
            {
                _commandCodes[action.code] = action.code == _baseNormalCodeId ? NormalCode :
                    CodeFactory.CreateNormalCode(action.code, new NormalCodeContext { Caster = this });
                if (IsRestCommand(action)) _commandCharges[action.code] = Mathf.Max(0, action.charges);
            }
        }

        private static CommandActionData LegacyAction(Code code, bool ultimate)
        {
            var entry = code == null ? null : CodeCatalog.Find(code);
            var markers = CodeCatalog.Markers(entry?.description ?? "");
            return new CommandActionData { code = code?.CatalogId ?? 0, name = code?.CodeName,
                description = CodeCatalog.Summary(entry?.description ?? "기존 대상 규칙을 사용합니다."),
                // 공격 형태와 단일 태그를 함께 선언한 코드만 수동 대상으로 바꾼다. 다중/유틸은 원 규칙 유지.
                target = code?.AttackForm > 0 && markers.Contains("#단일") && !markers.Contains("#다중") ? CommandTarget.EnemySingle : CommandTarget.Legacy,
                cost = ultimate ? CommandCost.Mana : CommandCost.Free };
        }

        private Unit _manualUltimateTarget;
        private int _manualUltimateActionId = -1;
        internal void SetManualUltimateTarget(Unit target)
        { _manualUltimateTarget = target; _manualUltimateActionId = GameManager.Instance.ActionScheduler.CurrentActionId; }
        internal void ClearManualUltimateTarget() { _manualUltimateTarget = null; _manualUltimateActionId = -1; }

        public CommandActionData CommandData(int code) => _commands.FirstOrDefault(a => a.code == code);
        public static bool IsRestCommand(CommandActionData a) => a.cost is CommandCost.ShortRest or CommandCost.LongRest;
        public int CommandCharges(CommandActionData a) => _commandCharges.GetValueOrDefault(a.code, Mathf.Max(0, a.charges));
        public List<Unit> CommandCandidates(CommandActionData a)
        {
            if (a == null) return new();
            bool Eligible(Unit target) => a.kind != "Normal" || a.code switch
            {
                >= 31000 and < 32000 => MartialCommands.AcceptTarget(this, a, target),
                >= 32000 and < 33000 => ArcaneCommands.AcceptTarget(this, a, target),
                >= 33000 and < 34000 => DivineCommands.AcceptTarget(this, a, target),
                _ => true
            };
            if (a.target == CommandTarget.Self) return isActive ? new() { this } : new();
            if (a.target is CommandTarget.AllySingle or CommandTarget.AllyAll)
                return CombatTargets.AliveAlliesIncludingSelf(this).Where(u => (!a.excludeCaster || u != this) && Eligible(u)).ToList();
            var enemies = CombatTargets.AliveEnemies(this);
            enemies.RemoveAll(u => a.shockedOnly && !u.HasStatusKey(ActionDot.Key(ActionDotKind.Shock)));
            enemies.RemoveAll(u => u.IsLegionCommander || a.attachedElectroOnly && !u.HasAttachedElement(BaseEnums.UnitElement.Electro));
            enemies.RemoveAll(u => !Eligible(u));
            if (a.target is CommandTarget.EnemySingle or CommandTarget.EnemyUpTo)
            {
                bool weapon = a.kind == "Normal" && (a.code is >= 31000 and < 32000 or 33011);
                int Rank(Unit u) => weapon ? u.CommandPriority : u.Priority;
                int highest = enemies.Count > 0 ? enemies.Max(Rank) : 0;
                enemies.RemoveAll(u => Rank(u) < highest);
                if (weapon && !IsRangedWeapon && GridManager.Instance != null)
                {
                    int front = GridManager.Instance.GetFrontColumn(true);
                    if (enemies.Any(u => u.currentCell?.xPos == front)) enemies.RemoveAll(u => u.currentCell?.xPos != front);
                }
            }
            return enemies;
        }
        public bool CanUseCommand(CommandActionData a, out string reason)
        {
            reason = "";
            if (a == null || !_commands.Contains(a) || !_commandCodes.TryGetValue(a.code, out var code) || code == null) reason = "행동 없음";
            else if (!isActive || !IsOnField || isControlled || isCasting || IsNormalAttackBlocked) reason = "행동 불가";
            else if (a.cost == CommandCost.Mana && UltimateResourceType != BaseEnums.UltimateResourceType.Mana ||
                     a.cost == CommandCost.Stack && UltimateResourceType != BaseEnums.UltimateResourceType.Stack) reason = "자원 종류 불일치";
            else if (a.cost is CommandCost.Mana or CommandCost.Stack && ManaCurr < Mathf.Max(0, a.amount)) reason = "자원 부족";
            else if (a.cost == CommandCost.SpellSlot && SpellSlotsRemaining < Mathf.Max(0, a.amount)) reason = "주문 슬롯 부족";
            else if (a.actionSurge && !(GameManager.Instance?.ActionScheduler?.CanActivateActionSurge(this) ?? false)) reason = "이번 차례 사용 불가";
            else if (IsRestCommand(a) && CommandCharges(a) <= 0) reason = "충전 없음";
            else if (a.code == 31003 && GameManager.Instance?.ActionScheduler?.ActionSurgeUsed == true) reason = "폭증 중 준비 불가";
            else if (a.code is >= 31000 and < 32000 && !MartialCommands.CanUse(this, a, out reason)) return false;
            else if (a.code is >= 32000 and < 33000 && !ArcaneCommands.CanUse(this, a, out reason)) return false;
            else if (a.code is >= 33000 and < 34000 && !DivineCommands.CanUse(this, a, out reason)) return false;
            else if (a.shockedOnly && CommandCandidates(a).Count == 0) reason = "감전 대상 없음";
            else if (a.target == CommandTarget.Legacy ? !code.HasValidTarget() : CommandCandidates(a).Count == 0) reason = "유효 대상 없음";
            return reason.Length == 0;
        }
        public CommandActionData PickAutoCommand()
        {
            if (HasClasses) return PickClassAction();
            foreach (var rule in _commandRules ?? new List<CommandAutoRule>())
            {
                var a = CommandData(rule.code);
                if (!CanUseCommand(a, out _) || (float)HpCurr / HpMax >= rule.selfHpBelow ||
                    CombatTargets.AliveAlliesIncludingSelf(this).Min(u => (float)u.HpCurr / u.HpMax) >= rule.allyHpBelow ||
                    CombatTargets.AliveEnemies(this).Count < rule.enemiesAtLeast || ManaCurr < rule.resourceAtLeast ||
                    IsRestCommand(a) && CommandCharges(a) < rule.chargesAtLeast ||
                    SpellSlotsRemaining < rule.slotsAtLeast ||
                    CombatTargets.AliveEnemies(this).Sum(u => (long)u.HpCurr) < rule.enemyHpTotalAtLeast ||
                    rule.requireTaunt && !CombatEffects().Any(e => e.TargetPriorityAdditiveModifier(this) > 0) ||
                    !string.IsNullOrEmpty(rule.absentStatus) && HasStatusKey(rule.absentStatus)) continue;
                if (rule.shockedEnemiesAtLeast > 0 && CombatTargets.AliveEnemies(this).Count(u => u.HasStatusKey(ActionDot.Key(ActionDotKind.Shock))) < rule.shockedEnemiesAtLeast) continue;
                if (rule.unpoisonedEnemiesAtLeast > 0 && CombatTargets.AliveEnemies(this).Count(u => !u.HasStatusKey(ActionDot.Key(ActionDotKind.Poison))) < rule.unpoisonedEnemiesAtLeast) continue;
                if (rule.eyesAtLeast > 0 && !CommandCandidates(a).Any(u => Codes.Command.CommandWeaveGardenTrait.Eyes(this, u) >= rule.eyesAtLeast)) continue;
                if (rule.readyElementalAttacker && ReadyElementalAttacker(a) == null) continue;
                if (rule.uncursedEnemiesAtLeast > 0 && CombatTargets.AliveEnemies(this).Count(u => !u.HasStatusKey(ActionDot.Key(ActionDotKind.Curse))) < rule.uncursedEnemiesAtLeast) continue;
                if (rule.enemyToughnessAtLeast > 0 && !CommandCandidates(a).Any(u => u.ToughnessCurr >= rule.enemyToughnessAtLeast)) continue;
                if (rule.allyHasDebuff && !CommandCandidates(a).Any(u => u.GetAllStatuses().Any(s => s.CountsAsDebuff))) continue;
                // 정수 자원과 데이터 비율을 직접 비교한다. 160/200과 float 0.8의 경계를 보존한다.
                if (rule.allyManaAtLeast > 0 && !CommandCandidates(a).Any(u => u.UltimateResourceType == BaseEnums.UltimateResourceType.Mana && u.ManaMax > 0 && u.ManaCurr >= u.ManaMax * (decimal)rule.allyManaAtLeast)) continue;
                if (rule.alliesWithoutShieldAtLeast > 0 && CommandPartsWithoutShield() < rule.alliesWithoutShieldAtLeast) continue;
                if (rule.allyWithoutShield && !CommandCandidates(a).Any(u => u.ShieldCurr <= 0)) continue;
                return a;
            }
            return _commands.LastOrDefault(a => !a.actionSurge && CanUseCommand(a, out _));
        }
        private int CommandPartsWithoutShield() => CombatTargets.AliveAlliesIncludingSelf(this).Count(u => u.ShieldCurr <= 0);
        public Unit PickAutoCommandTarget(CommandActionData action)
        {
            var targets = CommandCandidates(action);
            if (action == null || targets.Count == 0) return null;
            if (action.code is 33002 or 33012 or 33018) return targets.OrderByDescending(u => u.isControlled)
                .ThenBy(u => (float)u.HpCurr / u.HpMax).FirstOrDefault();
            if (action.code == 31024) return targets.OrderByDescending(HasWound).First();
            if (HasClasses && action.kind == "Normal")
            {
                if (IsAttackSpell(action)) return BestSpellTarget(action, targets).target;
                if (action.target == CommandTarget.AllySingle &&
                    (ArcaneCommands.IsPriestSpell(action.code) || action.code == 33009))
                    return BestSupportTarget(action, targets);
            }
            if (action.preferReadyElementalAttacker) return ReadyElementalAttacker(action) ?? targets.OrderByDescending(u => u.SpAtkCurr).FirstOrDefault();
            if (action.preferEyes) return targets.OrderByDescending(u => Codes.Command.CommandWeaveGardenTrait.Eyes(this, u)).FirstOrDefault();
            if (action.hostileUtility && action.toughnessReduction > 0) return targets.OrderByDescending(u => u.ToughnessCurr).FirstOrDefault();
            if (action.advance > 0 && action.excludeCaster) return targets.Where(u => u.UltimateResourceType == BaseEnums.UltimateResourceType.Mana).OrderByDescending(u => (float)u.ManaCurr / u.ManaMax).FirstOrDefault() ?? targets.FirstOrDefault();
            return action.target == CommandTarget.AllySingle ? targets.OrderBy(u => (float)u.HpCurr / u.HpMax).FirstOrDefault() :
                targets.OrderByDescending(u => u.Priority).ThenByDescending(u => action.preferDebuffs ? u.GetAllStatuses().Count(s => s.CountsAsDebuff) : 0).FirstOrDefault();
        }
        private Unit ReadyElementalAttacker(CommandActionData action)
        {
            // 주 딜러는 고유 물/번개 중 공격 초월기를 가진 최고 현재 특공 아군이다.
            var main = CommandCandidates(action).Where(u => u != this &&
                Combat.DirectAttack.InnateElement(u) is BaseEnums.UnitElement.Hydro or BaseEnums.UnitElement.Electro &&
                u.ActiveUltimateCode?.AttackForm > 0).OrderByDescending(u => u.SpAtkCurr).FirstOrDefault();
            return main != null && !main.isControlled && main.CanCastUltimateCode() &&
                main.ActiveUltimateCode.HasValidTarget() && !main.HasStatusKey("command.skill." + action.code) ? main : null;
        }
        internal bool SpendActionSurge(CommandActionData action)
        {
            if (!action.actionSurge || !CanUseCommand(action, out _)) return false;
            if (IsRestCommand(action)) _commandCharges[action.code] = CommandCharges(action) - 1;
            return true;
        }
        public bool ExecuteCommand(CommandActionData a, Unit target)
        {
            if (a == null || a.actionSurge || a.code == 31003 || !CanUseCommand(a, out _)) return false;
            if (a.target == CommandTarget.Self && target != null && target != this) return false;
            if (a.target is CommandTarget.EnemySingle or CommandTarget.EnemyUpTo or CommandTarget.AllySingle &&
                !CommandCandidates(a).Contains(target)) return false;
            if (ExecutingCommand != a || _normalBeforeCommand == null) PrepareCommandAction(a);
            _commandTarget = target;
            SnapshotClassAttack(a);
            if (a.cost is CommandCost.Mana or CommandCost.Stack) AddUltimateResource(-Mathf.Max(0, a.amount));
            if (a.cost == CommandCost.SpellSlot) SpellSlotsRemaining -= Mathf.Max(0, a.amount);
            if (IsRestCommand(a)) _commandCharges[a.code] = CommandCharges(a) - 1;
            _commandRunning = true;
            CastNormalCode();
            return true;
        }
        internal void PrepareCommandAction(CommandActionData action)
        {
            EndCommandAction();
            _normalBeforeCommand = NormalCode;
            NormalCode = _commandCodes[action.code];
            ExecutingCommand = action;
            _commandActionId = GameManager.Instance.ActionScheduler.CurrentActionId;
        }
        public IReadOnlyList<Unit> ResolveCommandTargets(IReadOnlyList<Unit> original, BaseEnums.CodeType type, IReadOnlyList<int> tags)
        {
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (type == BaseEnums.CodeType.Ultimate && scheduler?.ExecutingUnit == this &&
                CommandUltimate.target is CommandTarget.EnemySingle or CommandTarget.EnemyUpTo &&
                scheduler.ActingKind == ActionScheduler.ActionKind.Ultimate && scheduler.CurrentActionId == _manualUltimateActionId &&
                _manualUltimateTarget != null && (CommandUltimate.target != CommandTarget.EnemySingle || tags?.Contains(DamageTag.SingleTarget) == true))
                return SelectedCommandTargets(CommandUltimate, _manualUltimateTarget);
            if (ExecutingCommand == null || !_commandRunning || type != BaseEnums.CodeType.Normal || scheduler?.ExecutingUnit != this ||
                scheduler.ActingKind != ActionScheduler.ActionKind.Normal || scheduler.CurrentActionId != _commandActionId ||
                ExecutingCommand.target == CommandTarget.Legacy) return original;
            // 기존 단일 검격 뒤의 광역 파생 공격까지 수동 중심 하나로 줄이지 않는다.
            if (ExecutingCommand.target == CommandTarget.EnemySingle && tags?.Contains(DamageTag.SingleTarget) != true) return original;
            return SelectedCommandTargets(ExecutingCommand, _commandTarget);
        }
        public List<Unit> SelectedCommandTargets(CommandActionData a, Unit target)
        {
            if (a.target is CommandTarget.EnemyAll or CommandTarget.AllyAll or CommandTarget.Self) return CommandCandidates(a);
            if (target == null || !CommandCandidates(a).Contains(target)) return new();
            var result = new List<Unit> { target };
            if (a.target == CommandTarget.EnemyUpTo)
                result.AddRange(CombatTargets.AliveEnemies(this).Where(u => u != target && !u.IsLegionCommander)
                    .OrderByDescending(u => u.Priority).ThenBy(u => u.currentCell != null && target.currentCell != null ?
                        Mathf.Abs(u.currentCell.yPos - target.currentCell.yPos) : 0).Take(Mathf.Max(0, a.targetCount - 1)));
            return result;
        }
        public void EndCommandAction()
        {
            if (_normalBeforeCommand != null) NormalCode = _normalBeforeCommand;
            _normalBeforeCommand = null; ExecutingCommand = null; _commandTarget = null; _commandActionId = -1; _commandRunning = false;
        }
        public void RecoverCommandCharges(bool longRest)
        {
            RecoverSpellSlots(longRest);
            foreach (var a in _commands.Where(a => a.cost == CommandCost.ShortRest || longRest && a.cost == CommandCost.LongRest))
                _commandCharges[a.code] = Mathf.Max(0, a.charges);
        }
        private void RestoreCommandCharges(Core.UnitSaveData save)
        {
            if (HasClasses)
            {
                LoadClasses(_classDefinition, save.classSteps);
                if (CommandData(save.defaultCommand) is { cost: CommandCost.Free } fallback &&
                    (fallback.code is 31000 or 30025 or >= 32001 and <= 32009)) DefaultCommand = fallback.code;
            }
            SpellSlotsRemaining = save.commandSpellSlots == null ? SpellSlotsMax : Mathf.Clamp(save.commandSpellSlots.remaining, 0, SpellSlotsMax);
            foreach (var a in _commands.Where(IsRestCommand))
            {
                var entry = save.commandCharges?.FirstOrDefault(x => x.code == a.code);
                if (entry == null && HasClasses && (save.classSteps == null || save.classSteps.Count == 0))
                {
                    int previous = a.code switch
                    {
                        31010 => 30902, 31012 => 30083, 33001 => 30161, 33003 => 30047,
                        33005 => 30901, 33007 => 30027, 33008 => 30011, _ => -1
                    };
                    entry = save.commandCharges?.FirstOrDefault(x => x.code == previous);
                }
                _commandCharges[a.code] = entry == null ? Mathf.Max(0, a.charges) : Mathf.Clamp(entry.remaining, 0, a.charges);
            }
        }
        private void WriteCommandCharges(Core.UnitSaveData save)
        {
            save.classSteps = _classSteps.ToList();
            save.defaultCommand = DefaultCommand;
            save.commandSpellSlots = new Core.SpellSlotSaveData { remaining = SpellSlotsRemaining };
            save.commandCharges = _commands.Where(IsRestCommand).Select(a => new Core.CommandChargeSaveData
                { code = a.code, remaining = CommandCharges(a) }).ToList();
        }
    }
}
