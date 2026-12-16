using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Entities;
using Managers;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Codes.Restored
{
    /// <summary>실제 근위대 사망만 집계하고 최상위 행동의 종료 경계에서 전열을 보충한다.</summary>
    public sealed class CaesarLegion : UniquePassiveCode
    {
        public const int BossId = 13004, GuardId = 11901;
        private bool _active, _needsRefill;
        private Action<EventContext> _cleanup;
        public int Collapsed { get; private set; }
        public int CollapseCount => RequiredKills(Caster);
        public static int RequiredKills(Unit boss) => RestoredEnemyKit.Find(boss)?.LegionCollapseCountAt(boss.Level) ?? 12;
        public CaesarLegion(PassiveCodeContext context) : base(context) => CodeName = "군단 붕괴";

        public static List<Unit> Guards(Unit boss)
            => GridManager.Instance?.enemyList.Where(unit => unit != null && unit.IsOnField && unit.isActive &&
                unit.ID == GuardId && unit.IsEnemy == boss.IsEnemy && unit.currentCell != null &&
                unit.currentCell.xPos == GridManager.Instance.GetFrontColumn(true)).ToList() ?? new List<Unit>();

        public override void CastCode()
        {
            if (_active || Caster == null || !Caster.IsOnField) return;
            _active = true;
            Collapsed = 0;
            _needsRefill = false;
            _cleanup = _ => StopCode();
            Caster.AddListener(UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(UnitEventType.OnRoundEnd, _cleanup);
            ActionScheduler.AnyActionSequenceFinished += Refill;
        }

        // Unit.Die의 사망 이벤트·보상·칸 해제가 모두 끝난 뒤 호출한다.
        public static void GuardDied()
        {
            if (GameManager.Instance?.gameState != GameState.RoundInProgress) return;
            var boss = GridManager.Instance?.enemyList.FirstOrDefault(unit => unit != null && unit.IsOnField && unit.IsLegionCommander);
            var command = boss?.ActivePassiveCodes.OfType<CaesarLegion>().FirstOrDefault();
            // 아군의 개전 효과가 적 OnRoundStart보다 먼저 처치해도 집계를 시작한다.
            command?.CastCode();
            command?.Collapse();
        }

        private void Collapse()
        {
            if (!_active || !Caster.IsOnField || !Caster.isActive) return;
            int requiredKills = CollapseCount;
            if (Collapsed >= requiredKills) return;
            Collapsed++;
            int remaining = requiredKills - Collapsed;
            Caster.ModifyHp((int)(((long)Caster.HpMax * remaining + requiredKills - 1) / requiredKills));
#if !NTL_SIMULATION
            Effects.StatusPopup.ShowLegionCollapse(Caster);
#endif
            _needsRefill = remaining > 0;
            if (remaining > 0) return;

            // 퇴각은 Die를 호출하지 않는다. 마지막 실제 처치의 보상은 이미 처리됐다.
            foreach (Unit guard in Guards(Caster).ToList()) Retreat(guard);
            Unit boss = Caster;
            StopCode();
            Retreat(boss);
#if !NTL_SIMULATION
            if (GameManager.Instance?.gameState == GameState.RoundInProgress)
                GameManager.Instance.EndRoundByEnemyDefeat();
#endif
        }

        private static void Retreat(Unit unit)
        {
            unit.ClearCombatStateForRemoval();
            unit.DeactivateUnit();
        }

        public void Refill()
        {
            if (!_active || !_needsRefill || !Caster.IsOnField || !Caster.isActive ||
                GameManager.Instance?.gameState != GameState.RoundInProgress) return;
            _needsRefill = false;
            var grid = GridManager.Instance;
            int column = grid.GetFrontColumn(true);
            for (int row = 1; row <= 4; row++)
            {
                if (grid.enemyList.Any(unit => unit != null && unit.IsOnField && unit.currentCell != null &&
                    unit.currentCell.xPos == column && unit.currentCell.yPos == row)) continue;
                Unit guard = grid.SpawnUnit(column, row, true, GuardId, playEntry: true);
                if (guard == null) { _needsRefill = true; continue; }
                guard.ClearUltimateResource();
                grid.BeginEnemyCombatLife(guard);
            }
            grid.RequestFieldLayoutRefresh();
        }

        public override void StopCode()
        {
            if (!_active) return;
            _active = false;
            _needsRefill = false;
            ActionScheduler.AnyActionSequenceFinished -= Refill;
            Caster?.RemoveListener(UnitEventType.OnDeath, _cleanup);
            Caster?.RemoveListener(UnitEventType.OnRoundEnd, _cleanup);
        }
    }
}
