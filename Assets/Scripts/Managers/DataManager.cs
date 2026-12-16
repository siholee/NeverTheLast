using UnityEngine;
using YamlDotNet.Serialization;

namespace Managers
{
    /// <summary>
    /// Resources/Data/*.yaml 로더. DTO 클래스들은 Assets/Scripts/Data/에 있다.
    /// </summary>
    public class DataManager : MonoBehaviour
    {
        /// <summary>Resources 경로의 YAML을 T로 역직렬화한다. 파일이 없으면 null.</summary>
        private static T Load<T>(string resourcePath, bool strict = false) where T : class
        {
            TextAsset asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null)
            {
                Debug.LogError($"{resourcePath}.yaml not found.");
                return null;
            }

            var builder = new DeserializerBuilder();
            if (!strict) builder.IgnoreUnmatchedProperties();
            var deserializer = builder.Build();
            return deserializer.Deserialize<T>(asset.text);
        }

        public static AchievementDataList LoadAchievementDataList() => Load<AchievementDataList>("Data/91_achievements", true);

        public static ThemeIntroDataList LoadThemeIntroDataList() => Load<ThemeIntroDataList>("Data/81_theme_intros", true);

        public IntroDataList FetchIntroDataList() => Load<IntroDataList>("Data/00_intro");

        public UnitDataList FetchUnitDataList() => Load<UnitDataList>("Data/10_units");

        /// <summary>
        /// 인스턴스 없이 유닛 목록을 읽는다. 메인 메뉴 씬에는 DataManager 오브젝트가 없어
        /// 무한 모드 개방 여부를 판단할 때 이 경로를 쓴다.
        /// </summary>
        public static UnitDataList LoadUnitDataList() => Load<UnitDataList>("Data/10_units");

        /// <summary>파티 시너지·추천 편성. 자료실이 유닛마다 이 표를 읽는다.</summary>
        public SynergyDataList FetchSynergyDataList() => Load<SynergyDataList>("Data/30_synergies");
        public static SynergyDataList LoadSynergyDataList() => Load<SynergyDataList>("Data/30_synergies");

        public ItemDataList FetchItemDataList() => Load<ItemDataList>("Data/40_items");
        public static ItemDataList LoadItemDataList() => Load<ItemDataList>("Data/40_items");

        public ResourceTokenDataList FetchTokenDataList()
        {
            ResourceTokenDataList tokenDataList = Load<ResourceTokenDataList>("Data/50_tokens");
            if (tokenDataList is { tokens: not null }) return tokenDataList;
            Debug.LogError("Failed to deserialize ResourceTokenDataList.");
            return null;
        }

        public EnemyDataList FetchEnemyDataList() => LoadEnemyDataList();
        public static EnemyDataList LoadEnemyDataList()
        {
            var data = Load<EnemyDataList>("Data/60_enemies");
            data?.BindGrowthSettings();
            return data;
        }

        public RoundTypeDataList FetchRoundTypeDataList() => Load<RoundTypeDataList>("Data/70_rounds");

        public StageThemeDataList FetchStageThemeDataList() => Load<StageThemeDataList>("Data/80_stages");
        public static StageThemeDataList LoadStageThemeDataList() => Load<StageThemeDataList>("Data/80_stages");

        public RewardDataList FetchRewardDataList() => Load<RewardDataList>("Data/90_rewards");

        /// <summary>손그림 VFX 부품과 스킬 슬롯 조합 정의.</summary>
        public VfxDataList FetchVfxDataList() => Load<VfxDataList>("Data/96_vfx");

        /// <summary>SD 보정은 엄격하게 읽고 중첩 프레임/앵커도 검증한다. deform 생략 기본값은 true다.</summary>
        public static StageFigureDataList LoadStageFigureDataList()
        {
            StageFigureDataList data = Load<StageFigureDataList>("Data/97_stage_figures", true);
            if (data == null) throw new System.InvalidOperationException("97_stage_figures.yaml 누락");
            data.Validate();
            return data;
        }
    }
}
