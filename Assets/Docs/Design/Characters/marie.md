# 마리 테레즈 · ID 160

최종 갱신: **2026-12-12** · 🔸 검증 필요

**디바인 1 → 팔라딘 추천 · 원거리**. 상처 치료와 치유 파동의 횟수를 모두 소진해도 돌아올 자리의 긴급 치유와 고유 초월기를 사용할 수 있다.

승급과 기술 비용은 [클래스 규칙](../Detail_03_Character.md)을 따른다. 아래 고정 명령과 자동 선택 순서는 클래스 도입 전 기록이다.

[아군 목록](../Detail_08_Confirmed_Characters.md) · [명령 규칙](../Detail_02_Combat.md)

치유형 · Cryo · 마나120. 피해 고유 배율 두 값은1.0이다.

체력 1050(+94.5) · 공/특공 75/75(+4.875/4.875) · 방/특방 100/100(+7.5/7.5) · 속도 103 · 치확 5% · 치피 50%. 성장값은 레벨당 선형 가산이다. 원화/SD/SFX 구매 자산과 기존 GUID는 유지한다.

## 공유 기술 (개편 전)

정의·비용·충전·이름·설명은 21_command_skills.yaml 한 곳, 유닛은 skillIds/ultimateSkillId만 가진다. 충전은 유닛별·기술별이며 1단계의 {code,remaining} 저장을 그대로 사용한다.

| 구분·기술 | ID | 비용 | 효과 |
| --- | ---: | --- | --- |
| 일반 사격 | 30160 | 무료 | 단일 적에게 공격150% 피해. |
| 일반 부상 치료 | 30161 | 짧은 휴식당 3회 | 짧은 휴식당3회. 아군1명 대상 최대HP35% 치유. |
| 일반 치유의 노래 | 30901 | 긴 휴식당 3회 | 긴 휴식당3회. 아군 전체 각 대상 최대HP25% 치유. |
| 초월기 혁명의 메아리 | 31160 | 마나 전부 | 마나 전부. 아군 전체 각 대상 최대HP30% 치유와 모든 디버프 해제. |

## 특성 — 돌아올 자리 (34160)

필드 아군 치명타 피해에 마리 치명타 피해20% 가산. HP40% 이하 중 최저 비율 아군 대상 최대HP25% 우선 추가 치유, 자신의 일반 차례 사이1회.

필드 아군(자신·소환수 포함)의 치명타 피해에 마리의 치명타 피해20%를 가산한다. 자신의 이 오라가 스스로를 반복 증폭하지 않도록 자기 오라 기여분을 제외한 현재 치피를 사용한다. 소스 스탯 갱신과 행동 시작에 갱신하고 이탈·사망·StopCode·라운드 종료에 정리한다.

HP40% 이하인 생존 필드 아군 중 비율이 가장 낮은1명에게 대상 최대HP25% 우선 추가 치유를 예약한다. 자신의 일반 차례 시작마다 사용권1회를 열며, 예약 중 중복을 막고 실제 실행에서 사용한다. 실행 전에 최저HP 대상·생존·필드·제어 조건을 다시 검사한다. 취소는 사용권을 소비하지 않는다. 일반 사격은 치유나 얼음 부착을 하지 않는다. 혁명의 메아리는 제어를 포함한 모든 디버프를 공통 정화 경로로 해제한다.

## 자동 규칙 (개편 전)

자동 초월기는 데이터 autoAllyHpBelow=0.7에 따라 HP70% 미만 아군이 있을 때 예약한다. 수동 선택은 마나 최대 조건을 따른다.

위에서 처음 충족한 사용 가능 행동을 선택한다. 데이터: {"code":30901,"selfHpBelow":1.01,"allyHpBelow":0.45,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":1,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false} → {"code":30161,"selfHpBelow":1.01,"allyHpBelow":0.7,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":1,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false} → {"code":30160,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false}. 아군 단일 대상은 최저HP 비율을 우선한다. 충전 아끼기는 chargesAtLeast 조건으로 표현한다.

기존 클래스와 ID/표시 데이터는 보관하고 현재 유닛 슬롯만 새 코드로 바꿨다. Unity Play Mode·하네스·화면·모션·오디오·밸런스 검증은 미실행이다.
