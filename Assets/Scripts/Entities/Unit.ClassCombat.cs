using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Command;
using Combat;
using Effects.Negative;
using Managers;
using UnityEngine;
using Stat = BaseClasses.BaseEnums.StatType;

namespace Entities
{
    public partial class Unit
    {
        private int _firstAttackId = -1;

        private void BeginClassTurn()
        {
            _firstAttackId = -1;
            // 전열 보정은 현재 배치를 사용한다.
            if (DivineBranch == "팔라딘" && DivineLevel >= 7) RefreshDerivedAttributes();
        }

        private void ApplyClassStats(Stat stat, ref float percent, ref float flat)
        {
            bool scout = MartialBranch == "스카우트";
            bool guard = MartialBranch == "가디언";
            bool paladin = DivineBranch == "팔라딘";
            bool front = paladin && DivineLevel >= 7 && currentCell != null &&
                GridManager.Instance != null && currentCell.xPos == GridManager.Instance.GetFrontColumn(false);
            bool battlemage = ArcaneBranch == "배틀메이지" && ArcaneLevel >= 6;
            switch (stat)
            {
                case Stat.Attack:
                    if (scout && MartialLevel >= 4) percent += MartialLevel == 8 ? .24f : .12f;
                    if (battlemage) percent += .08f;
                    break;
                case Stat.SpecialAttack:
                    if (DivineBranch == "워락" && DivineLevel >= 4) percent += .12f;
                    if (ArcaneLevel >= 6 && ArcaneBranch == "아크메이지") percent += .10f;
                    if (battlemage) percent += .08f;
                    if (HasFeat("원소 숙련")) percent += .08f;
                    if (HasFeat("주문 집중")) percent += .08f;
                    break;
                case Stat.Speed:
                    if (scout && MartialLevel >= 7) percent += .06f;
                    if (ArcaneBranch == "프리스트" && ArcaneLevel >= 6) percent += .06f;
                    if (HasFeat("속공")) percent += .05f;
                    if (HasFeat("격려")) percent += .05f;
                    break;
                case Stat.MaxHp:
                    if (guard && MartialLevel >= 4) percent += .12f;
                    if (paladin && DivineLevel >= 4) percent += .12f;
                    if (HasFeat("강인한 몸")) percent += .08f;
                    break;
                case Stat.Defense:
                    if (guard && MartialLevel >= 6) percent += .15f;
                    if (paladin && DivineLevel >= 4) percent += .10f;
                    if (front) percent += .15f;
                    if (HasFeat("철벽")) percent += .08f;
                    break;
                case Stat.SpecialDefense:
                    if (guard && MartialLevel >= 8) percent += .15f;
                    if (front) percent += .15f;
                    break;
                case Stat.CritRate:
                    if (MartialLevel >= 5) flat += .08f;
                    if (HasFeat("정밀 공격")) flat += .06f;
                    break;
                case Stat.CritDamage:
                    if (MartialLevel >= 7) flat += .16f;
                    if (scout && MartialLevel >= 6) flat += .16f;
                    if (HasFeat("결정타")) flat += .1f;
                    break;
            }
        }

        private float _classAttackBonus = 1f;
        private void SnapshotClassAttack(CommandActionData action)
        {
            _classAttackBonus = 1f;
            if (!HasClasses || action.target is not (CommandTarget.EnemyAll or CommandTarget.EnemySingle or CommandTarget.EnemyUpTo)
                || action.ratio <= 0 || action.hostileUtility) return;
            int id = GameManager.Instance.ActionScheduler.CurrentActionId;
            if (_firstAttackId < 0) _firstAttackId = id;
            if (HasFeat("속공") && _firstAttackId == id && SpeedCurr >= 119.999f) _classAttackBonus *= 1.18f;
            if (HasFeat("정밀 공격") && CritChanceCurr >= .179999f && action.code is >= 31000 and < 32000 &&
                action.target == CommandTarget.EnemySingle) _classAttackBonus *= 1.12f;
            if (HasFeat("결정타") && CritMultiplierCurr >= 1.749999f && action.code is 31005 or 31011 or 31021)
                _classAttackBonus *= 1.18f;
            if (HasFeat("주문 집중") && SpellSlotsMax >= 5 && action.cost == CommandCost.SpellSlot &&
                action.code is >= 32000 and < 33000) _classAttackBonus *= 1.12f;
        }

        private float ClassDamageMultiplier(DamageContext hit)
        {
            if (!HasClasses) return 1;
            if (hit.HasTag(DamageTag.ElementalReaction))
                return HasFeat("원소 숙련") && CritChanceCurr >= .179999f ? 1.16f : 1;
            if (!_commandRunning || !IsResolvingScheduledNormalAction || hit.CodeType != BaseEnums.CodeType.Normal ||
                !DirectAttack.IsDirect(hit) || GameManager.Instance.ActionScheduler.CurrentActionId != _commandActionId) return 1;
            return _classAttackBonus;
        }

        private static bool HasWound(Unit target) => target.HasStatusKey(ActionDot.Key(ActionDotKind.Bleed)) ||
            target.HasStatusKey(ActionDot.Key(ActionDotKind.Poison));

        private static bool IsAttackSpell(CommandActionData a) => a.code is >= 32000 and < 33000 && a.ratio > 0 &&
            a.target is CommandTarget.EnemySingle or CommandTarget.EnemyUpTo or CommandTarget.EnemyAll;

        private static bool ReadyForPledge(Unit u) => !u.isControlled && u.CanCastUltimateCode() &&
            u.ActiveUltimateCode?.AttackForm > 0 && u.ActiveUltimateCode.HasValidTarget();

        private static float Progress(Unit u) => GameManager.Instance.ActionScheduler.ActionProgress(u);

        private static Unit BestSupportTarget(CommandActionData action, List<Unit> targets)
        {
            float AdvanceValue(float progress)
            {
                // 즉시 행동이 가능한 아군 중 앞당김이 가장 적게 낭비되는 쪽을 고른다.
                if (progress >= 1f) return -1f;
                return progress + action.advance >= 1f ? 2f - progress : progress;
            }
            float Value(Unit u) => action.code switch
            {
                32081 => u.AtkCurr,
                32082 => u.SpAtkCurr,
                32083 or 32084 or 32089 => -(float)u.HpCurr / u.HpMax,
                32085 => u.SpeedCurr,
                32095 or 33009 => AdvanceValue(Progress(u)),
                32096 => ReadyForPledge(u) ? 2f : (float)u.ManaCurr / Mathf.Max(1, u.UltimateManaRequired),
                _ => Mathf.Max(u.AtkCurr, u.SpAtkCurr)
            };
            return targets.OrderBy(u => u.HasStatusKey("command.skill." + action.code))
                .ThenBy(u => u.isControlled && action.code is not (32083 or 32084 or 32089))
                .ThenByDescending(Value).ThenByDescending(u => Mathf.Max(u.AtkCurr, u.SpAtkCurr)).First();
        }

        private static readonly ElementalReaction.Listing[] AutoReactions =
            ElementalReaction.AllReactions().Where(r => r.Kind != ReactionKind.Null).ToArray();

        // 대상 확장과 조건부 계수는 실제 주문과 공유한다. 피해 추정 중에는 명중 주사위나 부착을 실행하지 않는다.
        private (Unit target, float score, int kills) BestSpellTarget(CommandActionData action, List<Unit> candidates)
        {
            (Unit target, float score, int kills) best = (null, -1f, 0);
            float boost = ArcaneCommands.DamageBoost(this, action);
            foreach (var center in candidates)
            {
                var hits = ArcaneCommands.PreviewTargets(this, action, center);
                var tags = new List<int> { DamageTag.Spell, DamageTag.SpecialDamage, DamageTag.NormalAttack,
                    DamageTag.NonContactAttack, hits.Count > 1 ? DamageTag.MultiTarget : DamageTag.SingleTarget };
                int kills = 0;
                float score = 0;
                foreach (var enemy in hits)
                {
                    float ratio = ArcaneCommands.PreviewRatio(this, action, enemy, enemy == hits[0], hits.Count);
                    var probe = new DamageContext(this, Mathf.RoundToInt(SpAtkCurr * ratio), BaseEnums.CodeType.Normal, tags)
                    {
                        OutgoingDamageMultiplier = boost, DefenseStatMultiplier = ArcaneCommands.DefenseFactor(action.code),
                        ToughnessReduction = action.toughnessReduction, AppliesElement = action.elementChance > 0
                    };
                    int damage = CommandedAttackScope.EstimateFinalDamage(probe, enemy);
                    int hp = enemy.HpCurr + (action.code == 32124 ? 0 : enemy.ShieldCurr);
                    score += Mathf.Min(hp, damage) / Mathf.Max(1f, SpAtkCurr);
                    if (damage >= hp) { kills++; score += .8f; continue; }
                    if (enemy.HasToughness && Toughness.Estimate(this, Toughness.BaseReduction(probe)) >= enemy.ToughnessCurr)
                        score += .6f;
                    if (action.code is 32115 or 32116 && enemy.HasDamageOverTimeStatus()) score += action.code == 32116 ? 1f : .5f;
                    if (action.elementChance > 0 && enemy.HasAnyCombatElement && AutoReactions.Any(r =>
                        r.A == action.element && enemy.HasAttachedElement(r.B) ||
                        r.B == action.element && enemy.HasAttachedElement(r.A)))
                        score += .6f * DamageMitigation.EffectHitChance(this, enemy, action.elementChance, EffectHitScaling.Proportional);
                }
                if (score > best.score) best = (center, score, kills);
                if (action.target == CommandTarget.EnemyAll) break;
            }
            return best;
        }

        // 자동 선택은 수동 명령과 같은 잔여 횟수·대상·상태 검사를 통과해야 한다.
        private CommandActionData PickClassAction()
        {
            CommandActionData Pick(params int[] ids)
            {
                foreach (int id in ids)
                {
                    var a = CommandData(id);
                    if (a != null && CanUseCommand(a, out _)) return a;
                }
                return null;
            }
            var allies = CombatTargets.AliveAlliesIncludingSelf(this);
            var enemies = CombatTargets.AliveEnemies(this);
            if (allies.Count == 0 || enemies.Count == 0) return null;
            float Health(Unit u) => (float)u.HpCurr / u.HpMax;
            bool Debuff(Unit u) => u.ActiveStatuses.Any(s => !s.IsBattleRule && s.CountsAsDebuff);
            float critical = allies.Min(Health);
            int injured = allies.Count(u => Health(u) < .76f);
            bool boss = GameManager.Instance.RoundManager?.IsCurrentBossStage == true;
            bool first = ClassCommandIndex == 0;
            CommandActionData choice;
            if (Health(this) < .45f && (choice = Pick(31012)) != null) return choice;
            if (allies.Any(u => u.isControlled && Debuff(u)) && (choice = Pick(33018, 33002, 33012, 33007)) != null) return choice;
            if (injured >= 2)
            {
                if (allies.Any(Debuff) && (choice = Pick(33007)) != null) return choice;
                if (critical < .55f && CommandCandidates(CommandData(33013)).Count(u => Health(u) < .8f) >= 2 &&
                    (choice = Pick(33013)) != null) return choice;
                if (critical < .6f && (choice = Pick(33005)) != null) return choice;
                if (critical >= .45f && !Concentration.IsActive(this, "command.skill.33006") &&
                    (choice = Pick(33006)) != null) return choice;
            }
            if (critical <= .48f && (choice = Pick(33001, 33012, 33005, 33003, 33007)) != null) return choice;
            if (injured > 0 && allies.Any(Debuff) && (choice = Pick(33018, 33002)) != null) return choice;
            if (boss && first && TurnCount == 1 && (choice = Pick(31010, 31014, 33016, 33003, 33008)) != null) return choice;
            if (first && TurnCount == 1 && (choice = Pick(31006, 31014)) != null) return choice;
            if (boss && enemies.Any(Debuff) && (choice = Pick(33017)) != null) return choice;
            if (boss && TurnCount <= 2 && first && (choice = Pick(33015, 33014, 33009)) != null) return choice;
            if (critical < .65f && allies.Any(u => u.ShieldCurr <= 0) && (choice = Pick(33012, 31016, 33003)) != null) return choice;
            if (ID == 3 && ManaCurr >= 3 && enemies.Count > 1 && (choice = Pick(30005)) != null) return choice;
            if (ID == 164 && enemies.Any(u => CommandWeaveGardenTrait.Eyes(this, u) >= 2) &&
                (choice = Pick(30640)) != null) return choice;
            if ((choice = Pick(31024)) != null && CommandCandidates(choice).Any(HasWound)) return choice;
            if (enemies.Count > 1 && (choice = Pick(31021, 31004)) != null) return choice;
            if (!MartialCommands.HasCoating(this) && TurnCount <= 2 && first && (choice = Pick(32071, 31008)) != null) return choice;
            if (TurnCount == 1 && first && MartialBranch == "가디언" && (choice = Pick(31015)) != null) return choice;
            if (boss && first && TurnCount <= 2 && (choice = Pick(31013, 31017, 33004, 33011)) != null) return choice;
            if ((choice = Pick(31006, 31020, 31011, 31018, 31022, 31005, 31019, 31009, 31007, 31023)) != null) return choice;
            if (ArcaneLevel > 0)
            {
                bool concentrating = _commands.Any(a => (ArcaneCommands.IsConcentration(a.code) ||
                    a.code is 33003 or 33006 or 33008 or 33013) && Concentration.IsActive(this, "command.skill." + a.code));
                int live = enemies.Count(u => !u.IsLegionCommander);
                CommandActionData spell = null;
                float best = float.NegativeInfinity;
                bool finishing = false;
                foreach (var a in _commands)
                {
                    if (!IsAttackSpell(a) || concentrating && ArcaneCommands.IsConcentration(a.code) || !CanUseCommand(a, out _)) continue;
                    var hit = BestSpellTarget(a, CommandCandidates(a));
                    if (hit.target == null) continue;
                    // 마무리할 때는 가장 싼 주문, 그 외에는 유효 피해·처치·반응과 슬롯 소모를 비교한다.
                    bool finish = hit.kills == live;
                    float score = hit.score - a.amount * .1f;
                    if (finishing && (!finish || a.amount >= spell.amount)) continue;
                    if (!finish && score <= best) continue;
                    if (a.cost == CommandCost.Free && a.code != DefaultCommand && !hit.target.HasAnyCombatElement && hit.kills == 0) continue;
                    spell = a;
                    best = score;
                    finishing = finish;
                }
                if (finishing) return spell;
                if (first && !concentrating && (choice = Pick(32096)) != null &&
                    CommandCandidates(choice).Any(u => ReadyForPledge(u) && !u.HasStatusKey("command.skill.32096"))) return choice;
                if (first && (ArcaneBranch == "프리스트" || TurnCount == 1))
                {
                    if (!concentrating && (boss || injured >= 2) && (choice = Pick(32097)) != null) return choice;
                    if ((choice = Pick(32095)) != null && CommandCandidates(choice).Any(u =>
                        !u.isControlled && Progress(u) is >= .5f and < .85f)) return choice;
                    var support = _commands.Where(a => a.code is >= 32081 and <= 32094 &&
                        !(concentrating && ArcaneCommands.IsConcentration(a.code)) && (a.code != 32088 || enemies.Any(u => u.HasToughness)))
                        .OrderByDescending(a => a.amount).FirstOrDefault(a => CanUseCommand(a, out _) &&
                            !CommandCandidates(a).Any(u => u.HasStatusKey("command.skill." + a.code)));
                    if (support != null) return support;
                }
                if (!concentrating && first && TurnCount == 1 && (boss || live > 1) &&
                    allies.Any(u => u.AtkCurr > u.SpAtkCurr) && (choice = Pick(32069)) != null) return choice;
                if (boss && first && !HasStatusKey("command.skill.32070") && (choice = Pick(32070)) != null) return choice;
                if (spell?.cost == CommandCost.SpellSlot) return spell;
                if (SpellSlotsRemaining < 2 && ManaCurr + 20 < UltimateManaRequired && (choice = Pick(32000)) != null &&
                    _commands.Any(a => a.cost == CommandCost.SpellSlot && a.amount > SpellSlotsRemaining &&
                        a.amount <= SpellSlotsRemaining + ArcaneCommands.RecoverableSlots(this) && CommandCandidates(a).Count > 0))
                    return choice;
                if (spell != null) return spell;
            }
            if (injured >= 2 && (choice = Pick(33003)) != null) return choice;
            return Pick(DefaultCommand, 31000);
        }
    }
}
