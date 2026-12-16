# 바유 · ID 64

최종 갱신: **2026-12-12** · 🔸 검증 필요

**디바인 1 → 워락 추천 · 근거리**. 바람 칼날을 기본 명령으로 사용한다. 상처 치료와 고통스러운 상처는 기술별 휴식 횟수를 쓴다.

승급과 기술 비용은 [클래스 규칙](../Detail_03_Character.md)을 따른다. 아래 고정 명령과 자동 선택 순서는 클래스 도입 전 기록이다.

[아군 목록](../Detail_08_Confirmed_Characters.md) · [명령 규칙](../Detail_02_Combat.md)

지원형 · Anemo · 마나100. 피해 고유 배율 두 값은1.0이다.

체력 950(+85.5) · 공/특공 75/75(+4.875/4.875) · 방/특방 95/95(+7.125/7.125) · 속도 112 · 치확 5% · 치피 50%. 성장값은 레벨당 선형 가산이다. 원화/SD/SFX 구매 자산과 기존 GUID는 유지한다.

## 공유 기술 (개편 전)

정의·비용·충전·이름·설명은 21_command_skills.yaml 한 곳, 유닛은 skillIds/ultimateSkillId만 가진다. 충전은 유닛별·기술별이며 1단계의 {code,remaining} 저장을 그대로 사용한다.

| 구분·기술 | ID | 비용 | 효과 |
| --- | ---: | --- | --- |
| 일반 돌풍 | 30064 | 무료 | 단일 적 공격150%, 기본25%×특공/특방 바람 부착. |
| 일반 서풍 | 30065 | 마나 40 | 마나40. 아군1명의 행동을50% 앞당김. |
| 일반 태풍 | 30066 | 긴 휴식당 5회 | 긴 휴식당5회. 적 전체 공격160%, 기본25%×특공/특방 바람 부착. |
| 초월기 자유로운 방랑자 | 31064 | 마나 전부 | 마나 전부. 적 전체 공격200% 피해, 받는 피해+20% 2턴(기본75%×특공/특방). |

## 특성 — 바람이 남긴 길 (34064)

아군의 바람 포함 반응이 실제 발생한 적에게 방어력-20% 2턴, 기본75%×바유 특공/대상 특방 명중.

특성은 같은 편이 실제 발생시킨 Anemo 포함 반응 알림의 원래 적 대상에 방어력-20% 2턴을 추가한다. 바유 특공/대상 특방의 비례형 효과 명중(기본75%)과 공통 상태 저항을 각각 한 번 통과한다. 특방은 감소시키지 않는다. 확산 전달만 받은 다른 적은 새 반응이 없으면 이 특성 대상이 아니다.

특수행동 떠도는 삶(SP33064)은 바유 데이터에서 제외했다(사용자 결정, 2026-11-29). 로카팔라 묶음에 참여하지 않는다. 코드 클래스·팩토리·기술 정의는 보관하며 인드라 개발 때 다시 정한다. 🔸 검증 필요: 실제 묶음 미참여.

## 자동 규칙 (개편 전)

위에서 처음 충족한 사용 가능 행동을 선택한다. 데이터: {"code":30066,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":3,"resourceAtLeast":0,"chargesAtLeast":2,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false} → {"code":30065,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":40,"chargesAtLeast":0,"requireTaunt":false,"allyWithoutShield":false} → {"code":30064,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false}. 아군 단일 대상은 최저HP 비율을 우선한다. 충전 아끼기는 chargesAtLeast 조건으로 표현한다.

기존 클래스와 ID/표시 데이터는 보관하고 현재 유닛 슬롯만 새 코드로 바꿨다. Unity Play Mode·하네스·화면·모션·오디오·밸런스 검증은 미실행이다.
