using System;
using System.Collections.Generic;

namespace Core
{
    /// <summary>
    /// 계정 단위 캐릭터 해금 기록. 런이 끝나도 남는다.
    /// 2026-09 개편으로 육성 기록(서포트 카드 · 최종 스탯)은 훈련과 함께 사라졌다.
    /// </summary>
    [Serializable]
    public class TrainedCharacterCollection
    {
        public bool starterSwap20261129Applied;
        public List<int> unlockedStarterUnitIds = new();
        public List<int> pendingCharacterUnlockIds = new();
    }

    [Serializable]
    public class TokenSaveData
    {
        public int tokenId;
        public int amount;
    }

    [Serializable]
    public class ClassStep
    {
        public string school;
        public string branch;
        public string feat;
        public List<int> skills = new();
        public List<int> extraCharges = new();
    }

    [Serializable]
    public class UnitSaveData
    {
        public int unitId;
        public int currentHP;
        public int xPos;
        public int yPos;
        public bool isBench;
        /// <summary>전투 사이와 저장/불러오기에서 유지되는 궁극기 자원.</summary>
        public int ultimateResource;
        public List<CommandChargeSaveData> commandCharges;
        public List<ClassStep> classSteps;
        public int defaultCommand;
        // 구저장 누락은 SaveSystem이 원문에서 확인해 null로 복원한다(JsonUtility inline 객체 자동 생성 대응).
        public SpellSlotSaveData commandSpellSlots;
        // 스탯용 레벨과 경험치는 클래스 배정과 별개다.
        public int level = 1;
        public int exp;
        /// <summary>보상 코드(와 사건 패시브)의 ID. 칸 순서를 그대로 보존한다.</summary>
        public List<int> grantedPassiveCodeIds = new();
        public List<int> activeRewardCodeSlots = new();
        public List<int> storedRewardCodeIds = new();
        public List<RewardCodeInstanceData> activeRewardCodeInstances = new();
        public List<RewardCodeInstanceData> storedRewardCodeInstances = new();
        public List<PermanentStatSaveData> nectarStats = new();
        /// <summary>런 영구 중첩(아누비스의 영혼 등). 소수 몫까지 함께 옮긴다.</summary>
        public List<PermanentStackSaveData> permanentStacks = new();
    }

    /// <summary>코드 한 장의 고유 저장 상태. 장착 위치·보유자가 바뀌어도 그대로 옮긴다.</summary>
    [Serializable]
    public class RewardCodeInstanceData
    {
        public int codeId;
        public string instanceId;
        public float charge;
        public int acquiredStage = 1;
        public RewardCodeInstanceData Copy() => new() { codeId=codeId, instanceId=instanceId, charge=charge, acquiredStage=acquiredStage };
    }
    [Serializable]
    public class PermanentStatSaveData
    {
        public string stat;
        public float amount;
    }

    [Serializable]
    public class PermanentStackSaveData
    {
        public string key;
        public int value;
        public float fraction;
    }

    [Serializable]
    public class RunSaveData
    {
        public int version = CurrentVersion;
        // v8까지: 5스탯 · 훈련 · 서포트 카드 시대의 저장본.
        // v9: 2026-09 전면 개편. 8스탯 · 훈련 폐지 · 캐릭터 로스터 초기화로 유닛 스냅샷과 ID의 뜻이
        //     모두 바뀌었다. 이전 저장본은 불러오지 않고 폐기한다.
        // v11: 장비 · 개인 인벤토리 폐지, 공용 인벤토리와 짧은/긴 휴식 도입.
        // v12: 보상 코드 7칸 · 영구 중첩 · 비약/코드 도구 소모품. 유닛 스냅샷의 뜻이 바뀌어 v11은 폐기한다.
        // v13: 빈 자리를 포함한 활성 7칸 + 캐릭터별 코드 보관함. v12는 기존 활성 코드를 그대로 이관한다.
        // v14: 코드별 축전 저장량·고유 식별자·취득 스테이지, 넥타르 영구 스탯. v12/v13 보존 이관.
        // v15: 테마당 10라운드를 8라운드로 이관. 코드 인스턴스·축전량·넥타르는 보존한다.
        // v16: 기본8칸 보존, 매4테마 뒤 휴식·고정보스 추가. 기존 표시 테마·위치 보존 이관.
        // v17: 생명력 폐지·전멸 즉시 런 종료. v16의 런 위치·아군·보상·재화는 그대로 보존한다.
        // v18: 바이움 8슬롯. 기존 체크포인트 위치를 전투층으로 이관한다.
        // v19: 런별 테마 순환을 고정하여 콜로세움 추가 전 저장의 위치·레벨을 보존한다.
        public const int CurrentVersion = 19;
        // 기존 v19에서 누락되면 저장된 층 이전에 완료한 테마를 환산한다.
        public int lastClassBossStage;
        public List<int> themeRotationIds = new();
        // 부가 필드. 이전 저장은 출발 기록을 추측하지 않아 도전과제에서 제외한다.
        public string achievementRunId;
        public bool achievementEligible;
        public List<int> departureUnitIds = new();
        // 부가 필드: v18 저장과 호환. 완료 전 스토리는 첫 줄부터 재개한다.
        public int pendingThemeStoryId;
        public bool themeStoryCompanion;
        public bool themeStoryDeclined;
        public int currentStage;
        public int currentRound;
        public int killCount;
        public int rerollTicketCount;
        public int gold;
        public bool restUsedThisPreparation;
        public int shortRestCharges = 2;

        /// <summary>이번 준비 페이즈에 상점에서 산 횟수. 한도는 GameManager.MaxShopPurchases다.</summary>
        public int shopPurchaseCount;

        /// <summary>준비 화면에서 써 둔 전투 비약. 다음 전투 시작에 걸리고 비워진다. 0이면 없음.</summary>
        public int pendingTonicItemId;

        public List<TokenSaveData> tokens = new();
        public List<int> storedItemIds = new();
        public List<UnitSaveData> heroUnits = new();
        // 런당 1회 사건과 오디세이 오르페우스 합류 완료/포기를 함께 보존한다.
        public List<string> triggeredEventIds = new();

        /// <summary>이번 라운드의 테마. 0이면 불러온 뒤 새로 뽑는다.</summary>
        public int currentThemeId;

        /// <summary>아직 발생하지 않은 예약 사건의 ID. 순서를 그대로 보존한다.</summary>
        public List<string> pendingEventIds = new();

        /// <summary>귀중품 주머니. 값은 주울 때 확정된 것을 그대로 들고 간다.</summary>
        public List<Managers.ValuableHolding> valuables = new();
    }
}
