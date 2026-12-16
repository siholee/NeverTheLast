#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Codes.Passive.Reward;
using Combat;
using Core;
using Effects.Base;
using Effects.Buffs;
using Effects.Negative;
using Entities;
using Managers.UI.Screens;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private sealed class NewCodeHealReceived : BaseEffect
        {
            public NewCodeHealReceived() : base(0) { }
            public override float HealingReceivedMultiplierModifier(Unit unit) => 1.5f;
        }

        // 고유 초월기의 계수·원소·난수와 분리해 무료 재시전 수명만 검사한다.
        private sealed class NewRewardEchoProbe : BaseUltimateCode
        {
            private readonly Unit _target;
            public bool TargetAvailable = true;
            public readonly List<(bool replay, int damage, int healing, int shield)> Results = new();
            public NewRewardEchoProbe(Unit caster, Unit target) : base(new UltimateCodeContext { Caster = caster })
            { _target = target; CodeName = "메아리 검증"; }
            public override bool HasValidTarget() => TargetAvailable && _target != null && _target.isActive;
            protected override IEnumerator Perform()
            {
                var hit = new DamageContext(Caster, 100, CodeType.Ultimate,
                    new List<int> { DamageTag.UltAttack, DamageTag.SingleTarget, DamageTag.TrueDamage });
                _target.TakeDamage(hit);
                int hp = Caster.HpCurr, shield = Caster.ShieldCurr;
                Caster.Heal(100, Caster, ultimateCoefficient: true); Caster.AddShield(100, Caster, ultimateCoefficient: true);
                Results.Add((Caster.IsUltimateReplay, hit.ResolvedDamage, Caster.HpCurr - hp, Caster.ShieldCurr - shield));
                yield return null;
            }
        }

        private IEnumerator ScenarioRewardNewCodes(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); _cfActionIdSequence = 0;
            config.lineup = "party5_trio_mana";
            yield return EnsureLineup(config);
            bool enabled = true;
            yield return YvPrepareScene(config, value => enabled = value);
            DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
            Unit hero = CfAlly(120), passive = CfAlly(2);
            List<Unit> enemies = AliveEnemies();
            Unit enemy = enemies.First(), other = enemies.Skip(1).First();
            var game = GameManager.Instance;
            var scheduler = game.ActionScheduler;
            TmQuiet();
            foreach (Unit unit in AliveAllies()) TmEquip(unit);
            // 피격·치유 경계에서 정수 비율을 정확히 만들고 반복 타격 중 사망을 피한다.
            YvAddTestStatus(hero, 99980, "new_reward_hp", new StatModifierEffect(StatType.MaxHp, 100000 - hero.HpMax));
            hero.RestoreHpOutsideCombat(hero.HpMax);
            void Check(string label, bool result, string actual = "")
                => YvCheck("신규 보상 " + label, "2026-11-11 확정 판정", actual, result);
            void Equip(params int[] ids) => TmEquip(hero, ids);
            IEnumerator Extra(Unit actor, Action action) => NordAction(actor, ActionScheduler.ActionKind.Additional,
                s => s.EnqueueAdditional(actor, "new_reward_probe", "신규 보상 검사", action));
            DamageContext Hit(Unit actor, Unit target, int amount = 100, CodeType type = CodeType.Normal,
                int kind = DamageTag.NormalAttack, int range = DamageTag.SingleTarget, bool dot = false)
            {
                var damage = new DamageContext(actor, amount, type,
                    new List<int> { kind, range, DamageTag.TrueDamage }) { IsDamageOverTime = dot };
                target.TakeDamage(damage);
                return damage;
            }

            var pool = RewardManager.Instance.BuildCodePool();
            foreach (int id in NewRewardCode.Ids)
            {
                var entry = RewardCodeCatalog.Find(id);
                Check("등록·보상·상점 " + id, entry != null && RewardCodeFactory.IsImplemented(id) &&
                    entry.shopFixed && !entry.shopOnly && !entry.retired && entry.shopPrice == (entry.tier == 2 ? 150 : entry.tier == 3 ? 300 : entry.tier == 4 ? 600 : 1200) &&
                    pool.Any(card => card.codeId == id));
            }
            Check("신규 이름·T4 이동·기존 금강저 보존", RewardCodeCatalog.Find(NewRewardCode.SelfHarmGold).verbalName == "자해공갈단" &&
                RewardCodeCatalog.Find(NewRewardCode.Vajra).verbalName == "풍화륜" &&
                RewardCodeCatalog.TierOf(NewRewardCode.Vajra) == 4 && RewardCodeCatalog.TierOf(NewRewardCode.ThunderMachine) == 4 &&
                RewardCodeCatalog.Find(838).verbalName == "금강저");
            var stockMethod = typeof(ShopScreen).GetMethod("BuildCodeStock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var stock = (List<RewardDef>)stockMethod.Invoke(null, null);
            Check("513 retired·보상/상점/팩토리 제거", RewardCodeCatalog.Find(513).retired &&
                !RewardCodeCatalog.Find(513).shopFixed && RewardCodeFactory.IsImplemented(513) &&
                pool.All(card => card.codeId != 513) && stock.All(card => card.codeId != 513));

            int[] ladder = { 514, 669, 789, 858, 937 }, values = { 20, 30, 40, 55, 70 };
            Equip(514);
            for (int i = 0; i < ladder.Length; i++)
            {
                int id = ladder[i];
                if (i > 0) Check("초기 마나 같은 칸 대체 " + id,
                    hero.TryGrantRewardCode(id) && hero.RewardCodeSlots[0] == id && hero.RewardCodeIds.Count == 1 &&
                    hero.StoredRewardCodeIds.Contains(ladder[i - 1]));
                hero.PrepareRoundResources();
                YvAddTestStatus(hero, 99981, "new_reward_mana_efficiency", new ManaEfficiencyEffect(2));
                YvCode(hero, id).CastCode();
                YvCode(hero, id).CastCode();
                hero.GrantInitialMana(803, 10);
                Check("초기 마나 수치·합산·효율 제외·1회 " + id, hero.ManaCurr == values[i] + 10, hero.ManaCurr.ToString());
                Check("상시형 후보 제외 " + id, !passive.CanReceiveRewardCode(id, out _, out _, out _));
                hero.RemoveStatusByKey("new_reward_mana_efficiency");
            }
            TmEquip(passive, 937); passive.PrepareRoundResources(); YvCode(passive, 937).CastCode();
            Check("초기 마나 상시 자원 무효", passive.ManaCurr == passive.ManaMax);
            TmEquip(passive);

            Equip(); int priority = hero.Priority;
            Equip(NewRewardCode.Invisible);
            hero.ModifyHp(61000);
            Check("투명61% 미발동", hero.Priority == priority);
            hero.ModifyHp(60000); Check("투명60% 발동", hero.Priority == priority - 1);
            hero.Heal(1000, hero); Check("투명 회복 즉시 해제", hero.Priority == priority);
            Equip(); Check("투명 코드 해제", hero.Priority == priority);

            Equip(NewRewardCode.DivineComedy); hero.RemoveStatusByKey("verify_cf_hit"); CfEnsureEffectHit(hero, enemies);
            using (var log = new YvRecorder())
            {
                yield return Extra(hero, () => { Hit(hero, enemy, type: CodeType.Ultimate, kind: DamageTag.UltAttack); Hit(hero, enemy, type: CodeType.Ultimate, kind: DamageTag.UltAttack); });
                var reduction = enemy.GetAllStatuses().Single(s => s.Key == HealingReductionStatus.StatusKey);
                Check("신곡 실제 피해·2턴·동일 행동 대상1회", reduction.RemainingTurns == 2 &&
                    log.Negatives.Count(n => n.Grantor == hero && n.Target == enemy && n.Status.Key == HealingReductionStatus.StatusKey) == 1);
                int hp = enemy.HpCurr; enemy.Heal(100, enemy);
                Check("신곡 치유50%", enemy.HpCurr - hp == 50);
            }
            Equip(); Check("신곡 해제 정리", !enemy.HasStatusKey(HealingReductionStatus.StatusKey));
            Equip(NewRewardCode.DivineComedy);
            yield return Extra(hero, () => Hit(hero, enemy));
            Check("신곡 일반공격 미발동", !enemy.HasStatusKey(HealingReductionStatus.StatusKey));
            enemy.AddShield(100, enemy);
            yield return Extra(hero, () => Hit(hero, enemy, 0, CodeType.Ultimate, DamageTag.UltAttack));
            Check("신곡 실제 피해0 미발동", !enemy.HasStatusKey(HealingReductionStatus.StatusKey));
            enemy.RemoveShield(enemy.ShieldCurr);

            Equip(NewRewardCode.Nature); hero.ModifyHp(50000);
            YvAddTestStatus(hero, 99982, "new_reward_healing", new NewCodeHealReceived());
            hero.BeginTurn(); Check("대자연 잃은 체력10%·받는 치유150%", hero.HpCurr == 57500, hero.HpCurr.ToString());
            hero.RemoveStatusByKey("new_reward_healing"); hero.RestoreHpOutsideCombat(hero.HpMax);
            int healEvents = 0;
            void Healed(Unit target, Unit source, int effective, int overflow) { if (target == hero) healEvents++; }
            Unit.AnyHealed += Healed;
            try { hero.BeginTurn(); Check("대자연 가득 찬 체력 치유 이벤트0", healEvents == 0); }
            finally { Unit.AnyHealed -= Healed; }
            Equip(); hero.ModifyHp(50000); hero.BeginTurn(); Check("대자연 해제 미발동", hero.HpCurr == 50000);

            Equip(NewRewardCode.Guillotine); hero.RemoveStatusByKey("verify_cf_hit"); CfEnsureEffectHit(hero, enemies);
            yield return NordAction(hero, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(hero, 1));
            Unit debuffed = enemies.Single(u => u.HasStatusKey("reward_guillotine"));
            Check("단두대 실제 일반행동·방어15%·2턴", debuffed.GetAllStatuses().Single(s => s.Key == "reward_guillotine").RemainingTurns == 2 &&
                Mathf.Abs(debuffed.StatValue(StatType.Defense) - debuffed.BaseStat(StatType.Defense) * .85f) < .001f);
            yield return NordAction(hero, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(hero, 1));
            Check("단두대 비중첩 갱신", enemies.Sum(u => u.GetAllStatuses().Count(s => s.Key == "reward_guillotine")) == 1 &&
                debuffed.GetAllStatuses().Single(s => s.Key == "reward_guillotine").RemainingTurns == 2);
            Equip(); Check("단두대 해제", !debuffed.HasStatusKey("reward_guillotine"));
            Equip(NewRewardCode.Guillotine);
            yield return Extra(hero, () => Hit(hero, enemy, type: CodeType.Ultimate, kind: DamageTag.UltAttack));
            Check("단두대 초월기 제외", !enemy.HasStatusKey("reward_guillotine"));

            foreach (int id in new[] { NewRewardCode.SelfHarmGold, NewRewardCode.Gambler })
            {
                Equip(id); int gold = game.inventoryManager.Gold;
                float chance = id == NewRewardCode.SelfHarmGold ? .20f : .30f;
                float ratio = id == NewRewardCode.SelfHarmGold ? .03f : .05f;
                int successes = 0;
                for (int i = 0; i < 32; i++)
                {
                    // 전투 피드백의 별도 난수 소비와 분리하여 판정 직전에 같은 독립 시드를 고정한다.
                    int seed = i % 2 == 0 ? 4096 + i / 2 : 61111 + i;
                    bool win;
                    using (CombatRandom.BeginSeed(seed)) win = CombatRandom.value < chance;
                    int before = game.inventoryManager.Gold;
                    yield return Extra(id == NewRewardCode.SelfHarmGold ? enemy : hero, () =>
                    {
                        using (CombatRandom.BeginSeed(seed))
                        {
                            if (id == NewRewardCode.SelfHarmGold) Hit(enemy, hero, 1);
                            else { Hit(hero, enemy, 1); Hit(hero, enemy, 1); }
                        }
                    });
                    int expected = win && successes < 10 ? Mathf.Max(1, Mathf.RoundToInt(game.BaseBattleGoldReward * ratio)) : 0;
                    Check("확률 획득·다단 행동1회·상한 " + id + "/" + i, game.inventoryManager.Gold - before == expected,
                        (game.inventoryManager.Gold - before).ToString());
                    if (win && successes < 10) successes++;
                }
                Check("경제10회 총액 " + id, successes == 10 && game.inventoryManager.Gold - gold ==
                    10 * Mathf.Max(1, Mathf.RoundToInt(game.BaseBattleGoldReward * ratio)));
                Equip(id); gold = game.inventoryManager.Gold;
                yield return Extra(enemy, () => Hit(enemy, hero, 1, CodeType.Effect, DamageTag.PassiveAttack, dot: true));
                if (id == NewRewardCode.Gambler)
                    yield return Extra(hero, () => Hit(hero, enemy, 1, CodeType.Ultimate, DamageTag.UltAttack));
                Check("경제 지딜·비일반공격 미발동 " + id, game.inventoryManager.Gold == gold);
            }

            Equip(NewRewardCode.Barbarian);
            YvAddTestStatus(enemy, 99983, "new_reward_taunt", new TargetPriorityModifierEffect(100));
            var selected = new HashSet<Unit>();
            using (CombatRandom.BeginSeed(61111))
                for (int i = 0; i < 128; i++)
                {
                    var routed = AttackTargetRouter.Prepare(hero, new[] { enemy }, CodeType.Normal,
                        new[] { DamageTag.SingleTarget, DamageTag.NormalAttack }).Targets;
                    selected.Add(routed.Single());
                }
            Check("바바리안 우선도·도발 무시", selected.Contains(enemy) && selected.Contains(other));
            var all = AttackTargetRouter.Prepare(hero, enemies, CodeType.Ultimate,
                new[] { DamageTag.AllTarget, DamageTag.UltAttack }).Targets;
            var ally = AttackTargetRouter.Prepare(hero, new[] { passive }, CodeType.Normal,
                new[] { DamageTag.SingleTarget, DamageTag.NormalAttack }).Targets;
            Check("바바리안 전체·아군 대상 유지", all.SequenceEqual(enemies) && ally.Single() == passive);
            var multi = AttackTargetRouter.Prepare(hero, new[] { enemy, other }, CodeType.Special,
                new[] { DamageTag.MultiTarget, DamageTag.SpecialAttack }).Targets;
            Check("바바리안 소수 대상 중복 없음", multi.Count == 2 && multi.Distinct().Count() == 2);
            enemy.RemoveStatusByKey("new_reward_taunt");
            bool wasActive = other.isActive;
            other.isActive = false;
            try
            {
                using (CombatRandom.BeginSeed(61111))
                    for (int i = 0; i < 32; i++) Check("바바리안 쓰러진 대상 제외", !AttackTargetRouter.Prepare(hero,
                        new[] { enemy }, CodeType.Normal, new[] { DamageTag.SingleTarget }).Targets.Contains(other));
            }
            finally { other.isActive = wasActive; }
            Equip();

            // 새 전투의 동일 보유자에서 열을 바꾸어 개전 AV를 비교한다.
            var originalCell = hero.currentCell;
            var front = AliveAllies().First(u => u.currentCell != null && RewardT3Util.InColumn(u, true));
            var rear = AliveAllies().First(u => u.currentCell != null && RewardT3Util.InColumn(u, false));
            hero.currentCell = front.currentCell;
            Equip(NewRewardCode.Drummer); scheduler.BeginRound();
            Check("북치는 소년 전열0", scheduler.ActionProgress(hero) == 0);
            scheduler.EndRound(); hero.currentCell = rear.currentCell;
            scheduler.BeginRound(); Check("북치는 소년 후열50%", scheduler.ActionProgress(hero) == .5f);
            scheduler.EndRound(); scheduler.BeginRound(); Check("북치는 소년 전투당1회", scheduler.ActionProgress(hero) == 0);
            scheduler.EndRound(); hero.currentCell = originalCell; Equip();

            Equip(NewRewardCode.Fusion); hero.ClearUltimateResource();
            YvAddTestStatus(hero, 99981, "new_reward_mana_efficiency", new ManaEfficiencyEffect(2));
            yield return NordAction(hero, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(hero, 1));
            Check("핵융합 실제 완료·효율2배", hero.ManaCurr == 32, hero.ManaCurr.ToString());
            int mana = hero.ManaCurr;
            yield return Extra(hero, () => hero.Invoke(UnitEventType.OnNormalActionResolved, new EventContext(hero)));
            Check("핵융합 추가행동 완료 제외", hero.ManaCurr == mana);
            Check("핵융합 상시형 후보 제외", !passive.CanReceiveRewardCode(NewRewardCode.Fusion, out _, out _, out _));
            hero.RemoveStatusByKey("new_reward_mana_efficiency");

            hero.RemoveShield(hero.ShieldCurr); Equip(NewRewardCode.Aegis, 624);
            // 사다리 보호막 보너스를 먼저 활성화한 새 개전에서 기본량과 실제량을 비교한다.
            hero.RemoveStatusByKey("reward_opening_791"); hero.RemoveShield(hero.ShieldCurr);
            YvCode(hero, NewRewardCode.Aegis).CastCode();
            int shield = Mathf.RoundToInt(Mathf.RoundToInt((hero.StatValue(StatType.Attack) + hero.StatValue(StatType.SpecialAttack)) * 1.5f) * 1.2f);
            Check("아지스 공격·특공150%·공통 보호막20%", hero.ShieldCurr == shield, hero.ShieldCurr.ToString());
            YvCode(hero, NewRewardCode.Aegis).CastCode();
            Check("아지스 전투당1회", hero.ShieldCurr == shield);
            Equip(); hero.RemoveShield(hero.ShieldCurr);
            yield return Extra(hero, () => { }); Check("아지스 해제 뒤 미발동", hero.ShieldCurr == 0);

            Equip(NewRewardCode.Walls);
            float baseDefense = hero.StatValue(StatType.Defense), baseSpecial = hero.StatValue(StatType.SpecialDefense);
            yield return Extra(enemy, () => { Hit(enemy, hero, 1); Hit(enemy, hero, 1); });
            Check("성벽 동일 적 비중복8%", Mathf.Abs(hero.StatValue(StatType.Defense) - baseDefense - hero.BaseStat(StatType.Defense) * .08f) < .001f &&
                Mathf.Abs(hero.StatValue(StatType.SpecialDefense) - baseSpecial - hero.BaseStat(StatType.SpecialDefense) * .08f) < .001f);
            yield return Extra(other, () => Hit(other, hero, 1, CodeType.Effect, DamageTag.PassiveAttack, dot: true));
            Check("성벽 지속피해 제외", Mathf.Abs(hero.StatValue(StatType.Defense) - baseDefense - hero.BaseStat(StatType.Defense) * .08f) < .001f);
            yield return Extra(other, () => Hit(other, hero, 1));
            Check("성벽 서로 다른 적16%", Mathf.Abs(hero.StatValue(StatType.Defense) - baseDefense - hero.BaseStat(StatType.Defense) * .16f) < .001f);
            Equip(); Check("성벽 해제 초기화", Mathf.Abs(hero.StatValue(StatType.Defense) - baseDefense) < .001f);

            Equip(NewRewardCode.Vajra); float speed = hero.SpeedCurr;
            yield return NordAction(hero, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(hero, 1));
            yield return NordAction(hero, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(hero, 1));
            Check("풍화륜 일반행동2회 속도6", hero.SpeedCurr == speed + 6);
            yield return Extra(hero, () => hero.Invoke(UnitEventType.OnNormalActionResolved, new EventContext(hero)));
            Check("풍화륜 추가행동 제외", hero.SpeedCurr == speed + 6);
            Equip(); Check("풍화륜 해제 초기화", hero.SpeedCurr == speed);

            Equip(NewRewardCode.RepeatedTarget);
            for (int i = 0; i < 11; i++)
            {
                int first = 0, second = 0;
                yield return Extra(hero, () => { first = Hit(hero, enemy).ResolvedDamage; second = Hit(hero, enemy).ResolvedDamage; });
                int expected = 100 + 5 * Mathf.Min(i, 8);
                Check("미운 놈 행동 단위·8중첩 상한 " + i, first == expected && second == expected, first + "/" + second);
            }
            int dealt = 0;
            yield return Extra(hero, () => dealt = Hit(hero, other).ResolvedDamage);
            Check("미운 놈 대상 변경0 초기화", dealt == 100);
            yield return Extra(hero, () => dealt = Hit(hero, other).ResolvedDamage);
            Check("미운 놈 새 대상 재중첩", dealt == 105);
            yield return Extra(hero, () => dealt = Hit(hero, enemy, range: DamageTag.AllTarget).ResolvedDamage);
            Check("미운 놈 광역 중첩 유지", dealt == 105);
            yield return Extra(hero, () => dealt = Hit(hero, other).ResolvedDamage);
            Check("미운 놈 광역 대상 비교 제외", dealt == 110);
            yield return Extra(hero, () => dealt = Hit(hero, other, type: CodeType.Effect, kind: DamageTag.PassiveAttack, dot: true).ResolvedDamage);
            Check("미운 놈 지속피해 증폭 제외", dealt == 100);
            Equip(); yield return Extra(hero, () => dealt = Hit(hero, other).ResolvedDamage);
            Check("미운 놈 해제 초기화", dealt == 100);

            float attack = hero.StatValue(StatType.Attack);
            Equip(NewRewardCode.ThunderMachine);
            Check("뇌격기 현재 속도10당 공격3", Mathf.Abs(hero.StatValue(StatType.Attack) - attack - Mathf.Floor(hero.SpeedCurr / 10) * 3) < .001f);
            YvAddTestStatus(hero, 99984, "new_reward_speed", new StatModifierEffect(StatType.Speed, 10));
            Check("뇌격기 전투 중 속도 변화 반영", Mathf.Abs(hero.StatValue(StatType.Attack) - attack - Mathf.Floor(hero.SpeedCurr / 10) * 3) < .001f);
            hero.RemoveStatusByKey("new_reward_speed");
            YvAddTestStatus(hero, 99984, "new_reward_speed", new StatModifierEffect(StatType.Speed, 9 - hero.SpeedCurr));
            Check("뇌격기 속도9에서 공격 증가0", hero.SpeedCurr == 9 && Mathf.Abs(hero.StatValue(StatType.Attack) - attack) < .001f);
            hero.RemoveStatusByKey("new_reward_speed"); Equip();
            Check("뇌격기 해제 초기화", Mathf.Abs(hero.StatValue(StatType.Attack) - attack) < .001f);

            Equip(NewRewardCode.TimeTraveler);
            var traveler = (NewRewardCode)YvCode(hero, NewRewardCode.TimeTraveler);
            yield return Extra(hero, () => { });
            yield return Extra(enemy, () => { });
            yield return NordAction(passive, ActionScheduler.ActionKind.Special,
                s => s.EnqueueSpecial(passive, "new_time_special", "특수 제외", () => { }));
            Check("시간여행자 자신·적·특수행동 미집계", traveler.TachyonStacks == 0);
            for (int i = 0; i < 3; i++) yield return Extra(passive, () => { });
            Check("시간여행자 아군3회·타키온 아이콘", traveler.TachyonStacks == 3 &&
                hero.GetAllStatuses().Any(status => status.StatusName == "타키온" && NewRewardCode.TachyonCount(status) == 3));
            yield return CaptureStill("reward_new_codes_tachyon_three");
            int timeFirst = 0, timeSecond = 0, timeArea = 0;
            yield return Extra(hero, () =>
            {
                AttackTargetRouter.Prepare(hero, new[] { enemy }, CodeType.Passive, new[] { DamageTag.AdditionalAttack });
                Check("시간여행자 추가공격 시작 시 선소모", traveler.TachyonStacks == 0);
                timeFirst = Hit(hero, enemy, kind: DamageTag.AdditionalAttack).ResolvedDamage;
                timeSecond = Hit(hero, enemy, kind: DamageTag.AdditionalAttack).ResolvedDamage;
                timeArea = Hit(hero, other, kind: DamageTag.AdditionalAttack, range: DamageTag.AllTarget).ResolvedDamage;
            });
            Check("시간여행자3중첩36%·다단 광역 동일 행동", timeFirst == 136 && timeSecond == 136 && timeArea == 136);
            yield return Extra(hero, () => timeFirst = Hit(hero, enemy, kind: DamageTag.AdditionalAttack).ResolvedDamage);
            Check("시간여행자 소모 후0", traveler.TachyonStacks == 0 && timeFirst == 100);
            for (int i = 0; i < 12; i++) yield return Extra(passive, () => { });
            Check("시간여행자 상한10", traveler.TachyonStacks == 10);
            yield return Extra(hero, () => timeFirst = Hit(hero, enemy).ResolvedDamage);
            Check("시간여행자 일반공격은 증폭·소모 없음", timeFirst == 100 && traveler.TachyonStacks == 10);
            Equip(); Check("시간여행자 해제 초기화", traveler.TachyonStacks == 0 && !hero.GetAllStatuses().Any(status => status.StatusName == "타키온"));

            // 특수행동 진입 자체가 트리거이며 고유 기술이 실행될 필요는 없다.
            hero.RemoveStatusByKey("new_reward_hp");
            Equip(NewRewardCode.Otherworld);
            var journeyStats = new[] { StatType.MaxHp, StatType.Attack, StatType.Defense, StatType.SpecialAttack, StatType.SpecialDefense };
            var journeyBefore = journeyStats.ToDictionary(stat => stat, hero.StatValue);
            int journeyMax = hero.HpMax; hero.ModifyHp(hero.HpMax / 2); int journeyHp = hero.HpCurr;
            float journeySpeed = hero.SpeedCurr;
            yield return Extra(hero, () => { });
            Check("이세계 추가행동 미발동", hero.SpeedCurr == journeySpeed && hero.HpMax == journeyMax);
            for (int i = 0; i < 2; i++)
                yield return NordAction(hero, ActionScheduler.ActionKind.Special,
                    s => s.EnqueueSpecial(hero, "new_journey", "특수 진입 검사", () => { }));
            Check("이세계 특수2회5스탯8%·속도4", journeyStats.All(stat =>
                Mathf.Abs(hero.StatValue(stat) - journeyBefore[stat] - hero.BaseStat(stat) * .08f) < .01f) && hero.SpeedCurr == journeySpeed + 4);
            Check("이세계 최대 체력 증가분만큼 현재 체력 증가", hero.HpCurr == journeyHp + hero.HpMax - journeyMax);
            Check("이세계 특수 미보유 후보 제외", RewardCodeCatalog.Find(NewRewardCode.Otherworld).requiresSpecialAction &&
                !hero.CanReceiveRewardCode(NewRewardCode.Otherworld, out _, out _, out _) && !SpecialAction.CanUse(hero));
            Equip();
            Check("이세계 특수 미보유 실수령 제외·사용 가능 후보 포함",
                !hero.CanReceiveRewardCode(NewRewardCode.Otherworld, out _, out _, out _) &&
                SpecialAction.CanUse(passive) && passive.CanReceiveRewardCode(NewRewardCode.Otherworld, out _, out _, out _));
            Equip(NewRewardCode.Otherworld);
            for (int i = 0; i < 2; i++)
                yield return NordAction(hero, ActionScheduler.ActionKind.Special,
                    s => s.EnqueueSpecial(hero, "new_journey_end", "전투 종료 검사", () => { }));
            hero.Invoke(UnitEventType.OnRoundEnd, new EventContext(hero));
            Check("이세계 전투 종료 초기화", hero.SpeedCurr == journeySpeed && hero.HpMax == journeyMax);
            Equip();

            YvAddTestStatus(hero, 99980, "new_reward_hp", new StatModifierEffect(StatType.MaxHp, 100000 - hero.HpMax));
            TmQuiet();
            var ultimateField = typeof(Unit).GetField("UltimateCode", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var originalUltimate = hero.ActiveUltimateCode;
            var probe = new NewRewardEchoProbe(hero, enemy);
            ultimateField.SetValue(hero, probe);
            int echoPaid = 0;
            void EchoPaid(Unit actor, int amount) { if (actor == hero) echoPaid += amount; }
            Unit.AnyUltimateManaSpent += EchoPaid;
            try
            {
                Equip(NewRewardCode.Echo); hero.PrepareRoundResources(); hero.ModifyHp(hero.HpMax / 2);
                int echoTurns = hero.TurnCount;
                yield return CfRun(s => hero.FillUltimateResource(), () => probe.Results.Count >= 2 && !hero.HasPendingUltimateCopy && !hero.isCasting);
                Check("메아리 원본100·재시전40% 피해 치유 보호막", probe.Results.Count == 2 &&
                    probe.Results[0] == (false, 100, 100, 100) && probe.Results[1] == (true, 40, 40, 40));
                Check("메아리 자원 추가 소비·재귀 없음", echoPaid == hero.ManaMax && hero.TurnCount == echoTurns && !hero.HasPendingUltimateCopy);
                Equip(); probe.Results.Clear(); hero.PrepareRoundResources(); echoPaid = 0;
                yield return NordAction(hero, ActionScheduler.ActionKind.Ultimate, s => hero.FillUltimateResource());
                Check("메아리 미보유 미발동", probe.Results.Count == 1 && !hero.HasPendingUltimateCopy);
                Equip(NewRewardCode.Echo, 919); probe.Results.Clear(); hero.PrepareRoundResources(); echoPaid = 0;
                for (int i = 0; i < 3; i++)
                {
                    int expected = i == 2 ? 7 : (i + 1) * 2;
                    yield return CfRun(s => hero.FillUltimateResource(), () => probe.Results.Count >= expected && !hero.HasPendingUltimateCopy && !hero.isCasting);
                }
                Check("메아리·919 병용 원본3 무료4·카운트 제외", probe.Results.Count == 7 &&
                    probe.Results.Count(result => result.replay && result.damage == 40) == 3 &&
                    probe.Results.Count(result => result.replay && result.damage == 100) == 1 &&
                    hero.OriginalUltimateCount == 3 && echoPaid == hero.ManaMax * 3 && !hero.HasPendingUltimateCopy);
                Equip(NewRewardCode.Echo); probe.Results.Clear(); hero.PrepareRoundResources();
                probe.TargetAvailable = false; hero.FillUltimateResource(); hero.CastUltimateCode();
                Check("메아리 대상 없음 미발동·자원 유지", probe.Results.Count == 0 && hero.ManaCurr == hero.ManaMax && !hero.HasPendingUltimateCopy);
                probe.TargetAvailable = true;
                void RemoveReplayTarget(Unit actor, ActionScheduler.ActionKind kind)
                { if (actor == hero && kind == ActionScheduler.ActionKind.Ultimate) probe.TargetAvailable = false; }
                ActionScheduler.AnyActionFinished += RemoveReplayTarget;
                try { yield return CfRun(s => hero.FillUltimateResource(), () => probe.Results.Count >= 1 && !hero.HasPendingUltimateCopy && !hero.isCasting); }
                finally { ActionScheduler.AnyActionFinished -= RemoveReplayTarget; probe.TargetAvailable = true; }
                Check("메아리 원본 후 대상 재확인·대기 무료분 취소", probe.Results.Count == 1 && !hero.HasPendingUltimateCopy);
                probe.Results.Clear();
                void CancelEchoOriginal(Unit actor) { if (actor == hero && !hero.IsUltimateReplay) probe.StopCode(); }
                Unit.AnyUltimateCast += CancelEchoOriginal;
                try { yield return NordAction(hero, ActionScheduler.ActionKind.Ultimate, s => hero.FillUltimateResource()); }
                finally { Unit.AnyUltimateCast -= CancelEchoOriginal; }
                Check("메아리 원본 외부 중단 시 대기분 폐기", !hero.HasPendingUltimateCopy && probe.Results.All(result => !result.replay));
            }
            finally
            {
                Unit.AnyUltimateManaSpent -= EchoPaid;
                probe.StopCode(); hero.FinishUltimateAction(); Equip();
                hero.RemoveShield(hero.ShieldCurr);
                ultimateField.SetValue(hero, originalUltimate);
            }

            Equip(NewRewardCode.Challenge); hero.RestoreHpOutsideCombat(hero.HpMax);
            foreach (int requestedMana in new[] { 25, 50 })
            using (var log = new YvRecorder())
            {
                int paid = Mathf.Min(requestedMana, enemy.ManaMax);
                yield return Extra(enemy, () =>
                {
                    enemy.FinishUltimateAction(); enemy.ClearUltimateResource(); enemy.AddUltimateResource(paid);
                    enemy.CommitUltimateActivation();
                    Hit(enemy, hero, 1, CodeType.Ultimate, DamageTag.UltAttack);
                    Hit(enemy, hero, 1, CodeType.Ultimate, DamageTag.UltAttack);
                    enemy.FinishUltimateAction();
                });
                int amount = Mathf.RoundToInt(Mathf.Max(hero.StatValue(StatType.Attack), hero.StatValue(StatType.SpecialAttack)) * .02f * paid);
                var bonuses = log.Dealt.Where(h => h.Attacker == hero && h.DamageContext.HasTag(DamageTag.BonusDamage)).ToList();
                Check("도전 실제 소비 마나 비례·초월1회·전체 덧붙임", bonuses.Count == enemies.Count &&
                    bonuses.All(h => h.DamageContext.Damage == amount) && bonuses.Select(h => h.Target).Distinct().Count() == enemies.Count);
            }
            using (var log = new YvRecorder())
            {
                yield return Extra(enemy, () =>
                {
                    enemy.ClearUltimateResource(); enemy.CommitUltimateActivation();
                    Hit(enemy, hero, 1, CodeType.Ultimate, DamageTag.UltAttack); enemy.FinishUltimateAction();
                });
                Check("도전 소비0 미발동", !log.Dealt.Any(h => h.DamageContext.HasTag(DamageTag.BonusDamage)));
                yield return Extra(enemy, () => Hit(enemy, hero, 1));
                Check("도전 일반공격 미발동", !log.Dealt.Any(h => h.DamageContext.HasTag(DamageTag.BonusDamage)));
            }
            Equip();
            Equip(NewRewardCode.Challenge);
            using (var log = new YvRecorder())
            {
                yield return Extra(enemy, () =>
                {
                    hero.ModifyHp(1); enemy.ClearUltimateResource(); enemy.AddUltimateResource(50);
                    enemy.CommitUltimateActivation();
                    Hit(enemy, hero, 100, CodeType.Ultimate, DamageTag.UltAttack); enemy.FinishUltimateAction();
                });
                Check("도전 사망 시 미발동", !hero.isActive && !log.Dealt.Any(h => h.DamageContext.HasTag(DamageTag.BonusDamage)));
            }
            hero.ReviveAfterBattle();
            // 정상 라운드 종료에서 구독·개전 표식·전투 상태가 남지 않는지 검사한다.
            Equip(NewRewardCode.Vajra, NewRewardCode.ThunderMachine, NewRewardCode.RepeatedTarget,
                NewRewardCode.TimeTraveler, NewRewardCode.Otherworld, NewRewardCode.Echo);
            var endTraveler = (NewRewardCode)YvCode(hero, NewRewardCode.TimeTraveler);
            yield return Extra(passive, () => { });
            Check("시간여행자 종료 전 중첩 생성", endTraveler.TachyonStacks == 1);
            CombatRoundLifecycle.End(AliveAllies(), AliveEnemies());
            Check("전투 종료 전투 상태 제거", !hero.GetAllStatuses().Any(s => s.Key.StartsWith("reward_")) &&
                endTraveler.TachyonStacks == 0 && !hero.HasPendingUltimateCopy);
            OsFinish(enabled);
        }
    }
}
#endif
