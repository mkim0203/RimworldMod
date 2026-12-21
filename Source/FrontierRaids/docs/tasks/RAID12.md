# Frontier Raids — 습격 12

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


** 부자연적 재생 습격 **
아노말리 DLC 필요
급속 재생 기능을 가진 폰이 등장합니다.
재생 한계량은 림월드 기본 룰에 따라갑니다. (기지 가치에 따라 갑니다. 150~800)
이벤트 발생시 폰 등작확률 5%로 등장합니다. 최대 10명 등장합니다.
적대 폰은 의류 및 머리카락 색상을 폰 본인이 좋아하는 색상으로 염색하여 등장합니다.

---

## 작업 내역

- 등록 (2026-12-20 사용자): 요구사항 추가. 상태 대기.
- 조사 (2026-12-20, 1.7 Def·IL 확인): "급속 재생"은 Anomaly의 `RapidRegeneration` 헤디프(`Hediff_RapidRegeneration`)로 봄 [해석]. 원래 게임에서는 깨어난 부자연 시체(`AwokenCorpse` 변이체)에게 붙고, `UnnaturalCorpseTracker.TurnAwoken`이 `CombatPointsPerHpRegenCurve`(전투 포인트 → 재생 가능 HP)로 `SetHpCapacity`를 정함. 저장된 재생량을 다 쓸 때까지 상처를 빠르게 회복하고, 재생량이 남아 있는 동안은 죽지 않음(`preventsDeath`).
- 구현 방향 [해석]: 습격 폰 5%(최소 1, 최대 10)에게 `RapidRegeneration`을 붙이고, 재생 한계량은 원래 게임과 같은 곡선에 현재 습격 포인트를 넣어 정함. 선정 폰은 옷·머리카락을 선호색으로 염색(습격 1·2·3과 같은 `DyeApparelFavoriteColor`).
- 확인 필요:
  1. 재생 한계량 기준: 원래 게임 곡선은 "기지 가치"가 아니라 "전투(습격) 포인트"를 넣음. 습격 포인트도 기지 가치에서 나오므로 원래 곡선을 그대로 쓸지, "150~800" 범위로 직접 맞출지. 150~800이 곡선의 실제 값과 같은지는 구현 때 확인.
  2. 재생량이 남아 있으면 죽지 않는 원래 효과(`preventsDeath`)를 그대로 둘지.
  3. 인간형 세력의 습격에만 나오게 할지(습격 4·5처럼).
- 결정 (2026-12-20 사용자): 재생 한계량은 원래 게임 규칙 그대로(습격 포인트에 따라 자동, `CombatPointsPerHpRegenCurve`). 확인 필요 1 해결.
- 결정 (2026-12-20 사용자): 재생량이 남아 있는 동안 죽지 않는 원래 효과(`preventsDeath`) 그대로 둠. 확인 필요 2 해결.
- 결정 [해석]: 인간형 세력 습격에만 등장(확인 필요 3, 답 없음 → 습격 4·5와 같게).
- 구현 (2026-12-20): `FrontierRaid_UnnaturalRegeneration`(Anomaly 필요) + `IncidentWorker_RaidUnnaturalRegeneration`. 인간형 세력만. 도착한 습격 폰 5%(최소 1, 최대 10)에게 `RapidRegeneration` 헤디프를 붙이고 `SetHpCapacity`에 `UnnaturalCorpseTracker.CombatPointsPerHpRegenCurve`(비공개 static, Harmony로 읽음)에 `StorytellerUtility.DefaultThreatPointsNow(map)`을 넣은 값을 줌(원래 게임 `TurnAwoken`과 같은 계산, IL 확인). 선정 폰은 옷·머리카락 선호색 염색.
- 오류 수정 (2026-12-20 게임 테스트): 급속 재생 습격자에게서 매 틱 `HealthTickInterval` NullReferenceException. 원인(로그·IL 확인): 적 인간형이 쓰러질 때 '쓰러지면 사망' 확률에 걸리면 `CheckForStateChange`가 죽지 않는 폰(`HasPreventsDeath`)의 뇌에 `MissingBodyPart`를 붙임. 급속 재생 때문에 죽지 않아 같은 처리가 반복되고, 뇌가 없어 `GetBrain()`이 null → 부위 null인 '부위 없음'이 추가되어, 재생 처리의 부위 확인(`h.Part.parent`)에서 매 틱 NRE. → `Patch_Pawn_HealthTracker_AddHediff` Prefix가 부위 null인 `Hediff_MissingPart` 추가를 막고, `MapComponent_FrontierRaids.FinalizeInit`이 저장된 게임의 맵·월드 폰에서 그런 상태를 지움.
- 2026-12-21 사용자 결정: 급속 재생(RapidRegeneration)을 가진 적대 폰 몸 중앙에 Anomaly '부자연적 치유' 능력 아이콘(`UI/Abilities/UnnaturalHealing`)을 표시. 색은 같은 날 파란색에서 하늘색으로 변경. 4번 아이콘과 같은 방식(`SpecialistIconDrawer.TryDrawRegeneration`).
- 2026-12-21 사용자 결정(게임 테스트): 같은 세력으로만 나와서, 플레이어 적대 인간형 세력 중 균등 랜덤으로 고름(전투 편성이 있고 현재 포인트로 최소 편성을 채울 수 있는 세력). 맞는 세력이 없으면 게임 기본 세력 선택. 코드: `TryExecuteWorker` → `FrontierRaidUtility.RandomHostileHumanlikeFaction`(습격 2, 3과 같은 함수).
- 남은 일: 게임 안 테스트(재생량 수치, 죽지 않는 동작).
- 2026-12-21 사용자 보고: 코어 습격에 급속 재생을 가진 폰이 나옴. 원인: 습격 12에서 살아 도망간 습격자가 월드 폰으로 돌아가고, 게임이 다음 습격 때 월드 폰을 다시 불러 써서 급속 재생이 남은 채 나옴(게임 원본에서 급속 재생은 깨어난 시체에만 붙음). 살아 있는 일반 폰이 월드로 갈 때 급속 재생을 지우고, 불러올 때 이미 월드에 있는 폰도 정리. 빌드 통과.
- 2026-12-21 사용자 결정: 위 정리는 공통 설정 '도망간 습격자의 특수 효과 유지'(기본 켬)를 따름. 기본값에서는 급속 재생이 남고, 끄면 지움(COMMON.md).
