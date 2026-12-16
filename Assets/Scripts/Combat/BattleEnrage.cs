using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Effects.Buffs;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;
using YamlDotNet.Serialization;

namespace Combat
{
    [Serializable]
    public sealed class BattleEnrageSettings
    {
        public bool enabled;
        public float normalStartAv, bossStartAv, stepAv, atkPerStack, sustainCutPerStack;
        public void Validate()
        {
            float[] values = { normalStartAv, bossStartAv, stepAv, atkPerStack, sustainCutPerStack };
            if (values.Any(v => float.IsNaN(v) || float.IsInfinity(v)) || normalStartAv < 0 || bossStartAv < 0 ||
                stepAv <= 0 || atkPerStack < 0 || sustainCutPerStack < 0 || sustainCutPerStack > 1)
                throw new InvalidOperationException("격앙 전투 설정 값 오류");
        }
    }

    public sealed class BattleEnrage
    {
        public const string StatusKey = "battle_enrage";
        private sealed class RulesFile { public BattleEnrageSettings battleEnrage; }
        private static BattleEnrageSettings _defaults;
        // 원문 JSON을 유지해야 누락과 0/false를 구별할 수 있다. 전투마다 데이터 복사본에 병합한다.
        public static string MeasurementOverride { get; set; }
        public static BattleEnrageSettings Resolve(string input = null)
        {
            if (_defaults == null)
            {
                var asset = Resources.Load<TextAsset>("Data/98_battle_rules");
                if (asset == null) throw new InvalidOperationException("98_battle_rules.yaml 누락");
                _defaults = new DeserializerBuilder().Build().Deserialize<RulesFile>(asset.text).battleEnrage;
                _defaults.Validate();
            }
            var result = JsonUtility.FromJson<BattleEnrageSettings>(JsonUtility.ToJson(_defaults));
            if (!string.IsNullOrWhiteSpace(input)) JsonUtility.FromJsonOverwrite(input, result);
            result.Validate();
            return result;
        }

        public BattleEnrageSettings Settings { get; private set; }
        public int MaxStacks { get; private set; }
        public float? FirstAv { get; private set; }
        public bool Active { get; private set; }
        private StageKind _kind;
        private readonly Dictionary<Unit, int> _applied = new();
        public static int StacksAt(BattleEnrageSettings settings, StageKind kind, float av)
        {
            float start = kind is StageKind.Boss or StageKind.MidBoss ? settings.bossStartAv : settings.normalStartAv;
            return !settings.enabled || av < start ? 0 : 1 + Mathf.FloorToInt((av - start) / settings.stepAv);
        }
        public float SustainMultiplier(Unit receiver)
            => Active && receiver != null && !receiver.IsEnemy ? Mathf.Pow(1 - Settings.sustainCutPerStack, MaxStacks) : 1f;
        public void Begin(StageKind kind)
        {
            End(); Settings = Resolve(MeasurementOverride); _kind = kind;
            MaxStacks = 0; FirstAv = null; Active = true;
            Advance(0);
        }
        public void Advance(float av)
        {
            if (!Active) return;
            int stacks = StacksAt(Settings, _kind, av);
            if (stacks > MaxStacks)
            {
                bool first = MaxStacks == 0;
                MaxStacks = stacks;
                // AV는 행동 사이를 한 번에 건너뛴다. 최초로 실제 적용한 누적 AV를 남긴다.
                if (first) FirstAv = av;
                Sync();
                if (first)
                {
                    var enemy = _applied.Keys.FirstOrDefault(u => u != null && u.IsOnField);
                    if (enemy != null) Effects.StatusPopup.ShowBattleEnrage(enemy);
                }
            }
            else Sync();
        }
        public void Sync()
        {
            var grid = GridManager.Instance;
            if (!Active || MaxStacks == 0 || grid == null) return;
            foreach (var enemy in grid.enemyList.Concat(grid.summonList).ToArray())
                if (enemy != null && enemy.IsOnField && enemy.IsEnemy) Apply(enemy);
        }
        public void Apply(Unit enemy)
        {
            if (!Active || MaxStacks == 0 || enemy == null || !enemy.IsEnemy || !enemy.isActive) return;
            if (_applied.GetValueOrDefault(enemy) == MaxStacks && enemy.HasStatusKey(StatusKey)) return;
            enemy.RemoveBattleRuleStatus(StatusKey);
            var status = BuffStatus.Create(71628, StatusKey, "격앙", enemy, enemy,
                new StatModifierEffect(BaseEnums.StatType.Attack, Settings.atkPerStack * MaxStacks, true),
                description: $"격앙 {MaxStacks}중첩. 공격력·특수공격력 +{Settings.atkPerStack * MaxStacks:P0}(기본값에 가산). 아군 받는 치유·보호막 ×{Mathf.Pow(1 - Settings.sustainCutPerStack, MaxStacks):0.###}. 전투 규칙 · 해제 불가.");
            status.IsBattleRule = true;
            status.AffectedVfxPartId = Effects.Vfx.StatusAffectedVfx.SuppressPartId;
            status.DisplayStackCount = MaxStacks;
            status.AddEffect(new StatModifierEffect(BaseEnums.StatType.SpecialAttack, Settings.atkPerStack * MaxStacks, true));
            _applied[enemy] = MaxStacks;
            enemy.AddStatus(status);
        }
        public void Forget(Unit unit)
        {
            if (unit == null) return;
            _applied.Remove(unit);
            unit.RemoveBattleRuleStatus(StatusKey);
        }
        public void End()
        {
            Active = false;
            foreach (var unit in _applied.Keys.ToArray())
                if (unit != null) unit.RemoveBattleRuleStatus(StatusKey);
            _applied.Clear();
            // 마지막 전투 지표는 다음 Begin까지 보존한다.
        }
    }
}
