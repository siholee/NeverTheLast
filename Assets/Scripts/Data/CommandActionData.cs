using System;
using System.Collections.Generic;

namespace Managers
{
    public enum CommandCost { Free, Mana, Stack, ShortRest, LongRest, SpellSlot }
    public enum CommandTarget { EnemySingle, EnemyUpTo, EnemyAll, Self, AllySingle, AllyAll, Legacy }

    [Serializable]
    public class CommandActionData
    {
        public CommandActionData Copy() => (CommandActionData)MemberwiseClone();
        public BaseClasses.BaseEnums.UnitElement element = BaseClasses.BaseEnums.UnitElement.None;
        public bool excludeCaster;
        public bool preserveRemainingMana;
        public float manaRecovery;
        public float manaTargetBonus;
        public float manaTargetCap;
        public int code;
        public string name;
        public string description;
        public CommandCost cost;
        public int amount;
        public int charges = 1;
        public CommandTarget target = CommandTarget.EnemySingle;
        public int targetCount = 1;
        public float flat;
        public float ratio = 1;
        public float healRatio;
        public float damageReduction;
        public int priority;
        public int duration = 2;
        public string kind = "Normal";
        public BaseClasses.BaseEnums.StatType stat = BaseClasses.BaseEnums.StatType.Attack;
        public bool specialDamage;
        public bool normalizeFlatToBaseStat;
        public float elementChance;
        public int hits = 1;
        public float shieldRatio;
        public float advance;
        public float damageBonus;
        public float critBonus;
        public bool cleanse;
        public int cleanseCount;
        public bool curse;
        public bool hostileUtility;
        public float toughnessReduction = -1;
        public float toughnessEfficiencyBase;
        public float toughnessEfficiencyRatio;
        public bool regeneration;
        public bool casterHealth;
        public string resource;
        public int resourceGain;
        public float threshold;
        public float healthCost;
        public float attackPerHealth;
        public int attackDuration = 1;
        public float capacity;
        public float cap;
        public float statBonus;
        public float hitChance = .75f;
        public int limit = 1;
        public float outgoingReduction;
        public float healingReduction;
        public float dotBonus;
        public bool dispel;
        public bool field;
        public float debuffDamageBonus;
        public int debuffDamageCap;
        public bool actionSurge;
        public bool poison;
        public bool attachedElectroOnly;
        public bool dispelEvasion;
        public float defenseReduction;
        public float specialAttackReduction;
        public float dotTargetBonus;
        public float hitCountAttackBonus;
        public bool electroSourceVulnerability;
        public bool shockedOnly;
        public float specialDefenseReduction;
        public float casterSpecialAttackBonus;
        public float waterElectroBonus;
        public int waterElectroDuration;
        public bool allySpecialAttackSum;
        public float eyeDamageRatio;
        public int markCap = int.MaxValue;
        public bool preferEyes;
        public bool preferReadyElementalAttacker;
        public bool preferDebuffs;
        public int autoResourceAtLeast;
        public float autoAllyHpBelow = 1.01f;
    }

    // 위에서부터 처음 성립하는 규칙을 사용한다. 지정하지 않은 조건은 제한하지 않는다.
    [Serializable]
    public class CommandAutoRule
    {
        public int code;
        public float selfHpBelow = 1.01f;
        public float allyHpBelow = 1.01f;
        public int enemiesAtLeast;
        public int resourceAtLeast;
        public int chargesAtLeast;
        public int slotsAtLeast;
        public bool requireTaunt;
        public string absentStatus;
        public bool allyWithoutShield;
        public int alliesWithoutShieldAtLeast;
        public float allyManaAtLeast;
        public int enemyHpTotalAtLeast;
        public int shockedEnemiesAtLeast;
        public int unpoisonedEnemiesAtLeast;
        public int eyesAtLeast;
        public bool readyElementalAttacker;
        public int uncursedEnemiesAtLeast;
        public int enemyToughnessAtLeast;
        public bool allyHasDebuff;
    }
}

namespace Core
{
    [Serializable]
    public class SpellSlotSaveData { public int remaining; }

    [Serializable]
    public class CommandChargeSaveData
    {
        public int code;
        public int remaining;
    }
}
