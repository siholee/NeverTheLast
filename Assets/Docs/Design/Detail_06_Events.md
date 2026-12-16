# 상세 기획서 06 — 사건(이벤트)과 비주얼 노벨

> **3계층 문서.** 사건 데이터 스키마, 선택지 액션, VN 연출 필드, 인트로 시퀀스, 현재 사건 목록.
> 개념 정의는 [서브 기획서](GDD_Sub_Concepts.md) 6장을 본다.

최종 갱신: **2026-11-29**
관련 코드: `GameManager.cs`, `EventScheduler.cs`, `EventVisualNovelScreen.cs`, `UIManager.cs`, `AudioManager.cs`
관련 데이터: `80_stages.yaml` (`events`), `81_theme_intros.yaml`, `00_intro.yaml`

---

> 현행6테마는 모두 `eventStageInRound: 0`이며 `events: []`다. 아래의 일반 사건 스키마·5슬롯 규칙은 사건을 배치할 때 쓰는 기능 사양이다. 실제 운영 중인 첫 진입 이야기는 §6과 마지막 절을 따른다. 메인 메뉴 인트로·계정 도전과제 소개는 별개다.

## 1. 발생 규칙

| 항목 | 값 |
| --- | --- |
| 고정 슬롯 | 라운드 내 **5스테이지** |
| 판정 | `StageInRound == 5 && !IsFixedBossStage(Stage)` |
| 매칭 | 사건의 `themeId` + `stageInRound`가 현재 스테이지와 일치 |
| 임의 삽입 | `EventScheduler`로 페이즈 사이 어디든 예약 가능 |
| 폴백 | 조건에 맞는 사건이 없으면 `BuildFallbackEvent()`가 "{테마}의 갈림길"을 생성 |

### 1.1 발생 제한

| 필드 | 동작 |
| --- | --- |
| `oncePerRun: true` | 런당 1회. `RunManager._triggeredEventIds`로 추적, 세이브에 기록 |
| `blockedUnitIds: [24]` | 해당 유닛을 이미 보유 중이면 사건 자체가 발생하지 않음 |

### 1.2 흐름 제어

- 흐름(대사 진행, 선택 처리)은 **`GameManager`**가 담당한다
- 화면 연출은 **`EventVisualNovelScreen`**이 전담한다
- `UIManager`는 진입점(`ShowEventStagePanel` / `ShowEventResolution` / `HideEventStagePanel`)만 위임한다
- 사건 종료 후에는 `_eventResumeAction`(연속 동작)이 있으면 그것을, 없으면 `AdvanceToNextStage()`를 실행한다

## 2. 사건 데이터 스키마

```yaml
events:
  - id: example_recruit_event     # 고유 ID (oncePerRun 추적 키)
    themeId: 4                    # 실재하는 테마 ID
    stageInRound: 5
    triggerBossId: 0              # >0이면 그 보스 격파 직후 예약(슬롯 추첨을 타지 않음)
    triggerThemeId: 0             # >0이면 이 테마의 triggerStageInRound 슬롯 승리 직후 예약(슬롯 추첨을 타지 않음)
    triggerStageInRound: 0        # triggerThemeId와 함께 쓰는 내용 슬롯(1~10)
    requiresRunEventIds: []       # 이번 런에 이 중 하나라도 본 뒤에만 뜬다(체인)
    allowUnlockedRecruit: false   # true면 영구 해금한 유닛도 이번 런에 없으면 다시 합류를 제안
    requiresUnitInParty: 0        # >0이면 그 유닛이 일행에 있을 때만 뜬다(동행 대사 갈래)
    oncePerRun: true
    blockedUnitIds: [24]          # 이미 보유 중이면 사건 자체가 발생하지 않음
    title: 사건 제목
    dialogue:
      - speaker: 일행              # 유닛 아님 → 초상화 없이 내레이션
        text: 상황을 서술하는 문장.
      - speaker: 수르트            # 유닛 이름과 일치 → 초상화 자동 해석
        text: 화자의 대사.
    choices:
      - id: recruit_surtr
        text: 동행을 청한다.
        action: recruit
        grantUnitId: 24
        rosterFullText: 자리가 없다. 맞이하려면 누군가가 떠나야 할 것 같다.
        successText: 수르트가 일행에 합류했다.
        failureText: 자리를 비우지 못했다. 합류는 없던 일이 되었다.
```

## 3. 선택지 액션

| `action` | 동작 | 필요 필드 |
| --- | --- | --- |
| `continue` | 대사 종료 후 진행 | `successText` |
| `recruit` | 캐릭터 즉시 영입 | `grantUnitId`, `rosterFullText`(자리 없을 때) |
| `battle_recruit` | 전투 → 승리 시 영입 | `battleEnemyId`, `grantUnitId`, `failureText` |
| `battle_item` | 전투 → 승리 시 아이템 획득 | `battleEnemyId`, `grantItemId`, `failureText` |
| `pay_gold` | 골드 지불 | `goldCostPerStage` (× 현재 스테이지) |
| `grant_passive` | 패시브 부여 | `grantPassiveCodeId`, `grantPassiveToAll` |

### 3.1 선택지 카드 자동 표기

선택지 UI에는 다음이 자동으로 붙는다.

- 골드 비용 / 현재 보유 골드
- 전투 발생 여부
- 동료 획득 가능 여부
- 아이템 획득 가능 여부

플레이어가 카드만 보고 위험과 대가를 판단할 수 있어야 한다.

### 3.2 자리가 없을 때 — 떠나보낼 사람 고르기

`grantUnitId`가 붙은 선택지는 고르는 즉시 합류시키지 않는다. **먼저 자리를 묻는다**
(`GridManager.HasAvailableAllySlot()` — 대기석 5칸, 없으면 아군 필드 8칸).

자리가 하나도 없으면 합류 대신 **떠나보낼 사람을 고르는 화면**이 열린다.

같은 유닛이 이미 필드·대기석 어디에든 있으면 영입 후보에서 제외한다. 예약 뒤 편성이
바뀌거나 구버전 저장으로 선택지가 남아 있어도 선택 확정과 실제 스폰에서 다시 검사하여
동일 캐릭터의 두 번째 합류를 허용하지 않는다.

| 요소 | 내용 |
| --- | --- |
| 문구 | 선택지의 `rosterFullText`. 비우면 범용 기본 문구 |
| 후보 | 필드의 아군 전원 |
| 고르면 | 그 유닛이 일행을 떠나고, 기다리던 합류가 마저 진행된다(`successText`) |
| 포기하면 | 합류는 없던 일이 된다(`failureText`) |

무한 모드 단일화로 메인 캐릭터가 없어져, 누구든 떠나보낼 수 있다.

대기석 전용 합류(`grantToBench=true`)는 예외로 대기 동료만 후보가 되며, 필드 빈칸으로 우회하지 않는다. (2026-11-14)

> 이 분기가 없으면 자리가 없는 플레이어는 합류를 골랐는데 아무 일도 일어나지 않는 것을
> 본다 — 예전 `RecruitSupportUnit`은 경고 로그만 남기고 조용히 실패했다.

### 3.2 텍스트 치환

| 토큰 | 치환 대상 |
| --- | --- |
| `{cost}` | 계산된 골드 비용 |
| `{deity}` | `randomSpeakers` 사용 시 선택된 화자 이름 |

`{deity}`는 `title` / `speaker` / `text` / `portrait` 모두에 적용된다.
따라서 `portrait: "{deity}_PORTRAIT"` 형태로 화자별 초상화를 지정할 수 있다.

> 치환은 `StageEventDialogueData.CloneWithReplacement()`가 담당한다.
> **대사 필드를 추가할 때 이 메서드도 반드시 함께 갱신한다** — 누락하면 그 연출이 조용히 사라진다.

## 4. 비주얼 노벨 연출

블루 아카이브 스토리 화면을 참고한 구성.

### 4.1 화면 구성

| 요소 | 사양 |
| --- | --- |
| 대사 영역 | 불투명 상자 대신 **하단 그라데이션 스크림** 위에 직접 얹는다 (장면이 계속 보인다) |
| 이름표 | **기울어진 평행사변형**, 하늘색 `#3FA9F5`. `UISpriteFactory.Parallelogram()`이 런타임 생성, 9-슬라이스라 늘려도 기울기 유지 |
| 화자 초상화 | 화면 오른쪽에 크게. 첫 등장 시 떠오르는 연출, 같은 화자가 이어 말하면 재연출 없음 |
| 제목 | 좌상단, 하늘색 강조 바와 함께 |
| 텍스트 | 본문/제목 모두 그림자 처리 (장면 위에서도 읽히도록) |
| 선택지 | **흰 카드 + 남색 글씨 + 좌측 하늘색 스트라이프**, 호버 시 밝아짐 |

색상/도형은 `UISpriteFactory.Palette`와 `RoundedRect` / `Parallelogram` / `VerticalGradient`가 담당한다.
**아트 에셋 없이 스타일을 바꿀 수 있고, 다른 UI 화면에서도 재사용 가능하다.**

### 4.2 조작

| 조작 | 동작 |
| --- | --- |
| 화면 클릭 | 다음 대사. 타자기 진행 중이면 즉시 전체 출력 |
| **AUTO** (우상단 필 버튼) | 대사 완료 후 약 **1.4초** 간격 자동 진행 |
| **SKIP** (우상단 필 버튼) | 남은 대사를 건너뛰고 선택지로 이동 |

AUTO / SKIP은 선택지·결과 화면에서 숨겨진다.

### 4.3 대사 연출 필드

각 `dialogue` 항목에 선택적으로 붙인다.

| 필드 | 설명 |
| --- | --- |
| `portrait` | 초상화 키 (`Resources/Sprite/Portraits`의 분류 폴더·확장자 제외) |
| `standing` | 스탠딩 CG 파일명 |
| `emotion` | 표정. `{portrait}_{emotion}` 파일 우선, 없으면 기본 초상화로 폴백 |
| `effect` | `shake`(흔들림) / `bounce`(톡 튀기) / `flash`(화면 번쩍) / `none` |
| `sfx` | 1회 재생 효과음 (`Resources/Audio/SFX/{sfx}`) |
| `bgm` | 이 대사부터 재생할 BGM (`Resources/Audio/BGM/{bgm}`). `stop`이면 정지, 같은 곡이면 재시작하지 않음 |
| `textSpeed` | 타자기 속도 배율 (1 = 기본, 0.5 = 느리게, 2 = 빠르게) |

**표정이 바뀌면(같은 화자라도 초상화 이미지가 달라지면) 자동으로 살짝 튀는 연출이 들어간다.**

### 4.4 초상화 해석 규칙

우선순위 순으로 판정한다.

1. `portrait`를 직접 지정하면 그 값을 사용
2. 미지정 시 `speaker` 이름을 `10_units.yaml`의 유닛 `name`과 대조해 자동 해석
3. 둘 다 해당 없으면 **초상화 없이 내레이션처럼 표시** (예: 화자가 `일행`)

```yaml
dialogue:
  - speaker: 일행          # 유닛 아님 → 초상화 없음 (내레이션)
    text: 눈보라 속에서 이정표가 희미하게 빛난다.
  - speaker: 케찰코아틀     # 유닛 이름 일치 → 초상화 자동 해석
    text: 너희가 지닌 의지의 무게를 보여라.
  - speaker: 룬술사
    portrait: SEI_PORTRAIT # 유닛 아닌 화자는 직접 지정
    text: 룬을 건드리지 않는 편이 좋겠군.
```

### 4.5 에셋 누락 처리

**오디오·표정 에셋이 없어도 조용히 무시된다** (같은 이름은 1회만 로그).
데이터를 먼저 작성해 두고 나중에 파일만 넣으면 그대로 살아난다.

볼륨은 `SettingsManager`의 Music / Sfx 값을 따른다. 오디오는 `AudioManager`가 담당한다.

### 4.6 에디터 미리보기

플레이 모드에서 **F9** — 현재 테마의 사건을 미리보기로 실행한다.
스테이지 진행이나 `oncePerRun` 기록에는 영향을 주지 않는다.

## 5. 인트로 시퀀스

새 여정(New Game) 시작 시 **캐릭터 선택 전에** 재생된다 (포켓몬식 오프닝).

| 항목 | 내용 |
| --- | --- |
| 데이터 | `Assets/Resources/Data/00_intro.yaml`의 `intros` 목록 |
| 구조 | 사건(`StageEventData`)과 **동일** — VN 화면이 그대로 재생한다 |
| 종료 | `choices`가 없으면 마지막 대사 후 **자동 종료** (`GameManager.AdvanceEventDialogue`) |
| 호출 | `GameManager.PlayIntroThen()`이 id `new_game_intro`를 찾는다 |
| 누락 시 | 인트로 데이터가 없으면 건너뛰고 캐릭터 선택으로 진행 — **데이터 누락이 진행을 막지 않는다** |

새 인트로를 추가하려면 `intros`에 항목을 넣고 id를 맞추거나, 다른 id로 호출부를 지정한다.


## 6. 현행 테마 이야기와 영입

`80_stages.yaml`은6테마8전투 순환과 빈 사건 목록을 사용한다. 현재 진입 이야기는 `81_theme_intros.yaml`에 있는 항목만 실행한다.

| 테마 ID | 이름 | 표준 첫 진입층 | 진입 이야기 | 실제 영입 |
| --- | --- | ---: | --- | --- |
| 24 | 바이움 | 1 | 공허의 전선 | 없음 |
| 23 | 레기온 | 9 | 끝나지 않는 행군 | 없음 |
| 21 | 오디세이 | 17 | 죽음의 경계를 건너온 노래 | 오르페우스(25), 대기석 |
| 25 | 일본 창공 전선 | 25 | 없음 | 없음 |
| 26 | 일본 지상 전선 | 33 | 달 아래 남은 상처 | 츠쿠요미(45), 대기석 |
| 22 | 콜로세움 | 41 | 없음 | 없음 |

과거 `japan_sky_moonlit_reinforcement` 등의 예약 영입 행은 현재 데이터에 없다. NPC 등장과 실제 영입은 구분하며, 현재 합류 유닛은 `ThemeIntroData.recruitUnitId`를 원본으로 삼는다. 값이 없거나0이면 합류하지 않는다.

## 7. 작성·검증

id·themeId·trigger 참조, 선택지의 실제 action, 부여할 유닛/아이템/코드의 존재, 실패/거절/자리 부족 문구를 확인한다.
CloneWithReplacement·speaker/staging·skip/auto·예약 중복·저장 복원을 검증한다. 원문 서사와 현행8스탯 전투 결과를 혼동하지 않는다.
미리워크 인물 영입과 새 도입부는 [백로그](Design_Backlog.md)·[서사 원고](../Narrative/First_Start_Intro.md)에 남긴다.

## 오디세이 오르페우스 합류

수정일 2026-11-17. 구현됨. Play 기능 검사 범위는 [검증 보고서](../../../Logs/ThemeStory20261117/Report.md)를 따른다.

런에서 오디세이 테마(ID 21)의 첫 편성 직전 진입 스토리 안에서 오르페우스(ID 25)를 대기석에 영입한다. 표준 순환의 첫 진입은 17층이다. 이미 필드·대기석에 있으면 [합류] 묶음을 생략하고 [동행] 대사를 사용한다. 필드 배치는 유지한다.

원고는 [테마 진입 스토리](../Narrative/Theme_Intros.md), 데이터는 `81_theme_intros.yaml`이다. 세이의 “좋아, 환영해. 자리를 비워 둘게.” 뒤 합류하고, 성공 시 초상 배너를 1.5초 또는 클릭까지 표시한다. 별도 사건 알림은 띄우지 않는다. 건너뛰기도 합류를 실행하고, 만원이면 선택을 기다린다.

기존 grantUnitId 영입 경로에 grantToBench를 지정한다. HasAvailableAllySlot과 대기석 빈칸을 확인하고 대기석이 가득 차면 기존 떠나보낼 사람 화면을 연다. 대기석 전용 합류는 대기 동료를 후보로 제공하며 포기를 허용한다. 필드 빈칸으로 자동 합류하지 않는다. 영입 유닛의 레벨·코드 칸·저장은 기존 SpawnUnit 규칙을 따른다.

완료·이미 있음·포기는 기존 `RunSaveData.triggeredEventIds`에 `odyssey_orpheus_join`을 남긴다. 스토리 완료는 `theme_intro_21`로 구분한다. 구버전 저장의 필드 누락은 빈 기록으로 복원하며 다음 오디세이 준비 진입에서 스토리를 제시한다. 진행 중 저장은 시작 갈래와 포기 여부를 보존해 스토리 첫 줄부터 재개하고 합류는 중복 실행하지 않는다. NEW 표시와 오르페우스 사용 선택의 자유를 유지한다. 종료 후 같은 준비·전투 흐름을 계속한다.

## 일본 지상 전선 츠쿠요미 합류

수정일 2026-11-29. 🔸 검증 필요.

테마26의 런 첫 진입 준비 직전에 세이가 지맥 갑피·백귀의 고치를 지속피해로 침식시키는 전선을 소개한다. 츠쿠요미(45)의 합류 대사 뒤 대기석에 합류시키고 그 순간 계정 해금한다. 대기석이 가득 차면 대기 동료만 떠나보낼 수 있으며 합류 포기도 허용한다. 합류·포기 확정 모두 `AddStarterUnlock(45, announce:true)`로 기존 해금 알림을 즉시 연다. 알림을 확인하는 동안 이야기의 진행·입력은 멈춘다. 이미 필드·대기석에 있으면 합류 없이 동행 대사로 진행한다. 계정에 이미 해금돼 있어도 새 런에서 만남과 합류 제안을 다시 한다.

공통 영입 로직은 테마의 `recruitUnitId`를 사용하며 초상·합류 배너·만원 문구도 해당 유닛을 따른다. 오디세이의 대사·알림 정책과 `odyssey_orpheus_join` ID는 유지한다. 다른 테마는 `theme_recruit_<themeId>`를 사용하므로 츠쿠요미는 `theme_recruit_26`이다. 이야기 완료는 기존 `theme_intro_<themeId>`이며 두 완료 기록을 혼동하지 않는다. 시작 갈래·포기 여부·합류 완료를 기존 런 저장 필드에 보존하여 재개 시 중복 합류·중복 해금 알림을 방지한다. 이야기는 매 런 테마 첫 진입에 한 번이며 같은 런의 다음 순환에는 다시 나오지 않는다.