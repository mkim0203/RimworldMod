# 습격 21 코드 위치: 중력부양선 비상 착지

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 설정)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidGravship.cs` | `IncidentWorker_RaidGravship` | 세력·모양·자리를 고르고 `MapComponent_PirateGravship.BeginLanding` 호출 |
| 같은 파일 | `PirateShipLayout` | ▷ ○ □ 설계도(선체, 문, 엔진, 추진기 3개, 분사 자리). 크기는 `Inside`, 내부 가구 배치는 `Furnish`. 가구 종류는 `PirateShipFurniture`, 실제로 놓는 곳은 `MapComponent_PirateGravship.PlaceIn` |
| 같은 파일 | `PirateShipSite` | 네 모서리에서 빈자리 찾기 |
| 같은 파일 | `PirateShipCargo` | 화물 3종, 가치 계산(`ValuePerPoint`, `MinValue`, `MaxValue`) |
| `MapComponent_PirateGravship.cs` | `MapComponent_PirateGravship` | 진행 상태(저장됨): 착륙 → 대기 3시간 → 수리 → 이륙 / 총공격 / 전멸. 시간 상수도 여기. 피해 10% 총공격 전환은 `HeavyLosses`(`AssaultLossFraction`), `structure`의 null(부서진 건물)은 세야 하므로 지우지 않음 |
| 같은 파일 | `Building_PirateGravEngine` | 해적 중력 엔진(점유 불가, 남은 시간 표시) |
| 같은 파일 | `LordJob_PirateGravship`, `LordToil_PirateGravship` | 방어 + 수리 무리 |
| 같은 파일 | `JobGiver_DefendPirateGravship` | 반격(2026-12-31). 대상 판단은 `MapComponent_PirateGravship.CanRespondTo`, 공격자 기록은 `RememberAggressor`/`UpdateResponse`(1초마다, 멀어지면 쫓기 중단), 피격은 `LordToil_PirateGravship.Notify_PawnDamaged`. 근접 해적의 대상 거리는 게임이 `PawnDuty.radius`(`DutyRadius`)로 한 번 더 제한함(`AttackTargetFinder.BestAttackTarget`) |
| 같은 파일 | `JobGiver_RepairPirateThruster`, `JobDriver_RepairPirateThruster` | 추진기 수리, 이륙 1시간 전 탑승 |
| 같은 파일 | `PirateShipCutscene`와 `Patch_*` 8개 | 게임 원본 착륙·이륙 연출 연결(아래) |

Def
- 습격: `1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (`FrontierRaid_Gravship`, raidNumber 21, minColonyWealth 100000)
- 엔진: `1.7/Defs/ThingDefs/FrontierRaids_PirateGravship.xml` / 행동: `1.7/Defs/DutyDefs/FrontierRaids_PirateGravshipAI.xml` (DutyDef, JobDef)
- 번역: `FrontierRaids_Gravship*`(영문·한글 Keyed), 한글 DefInjected(IncidentDef, ThingDef, JobDef)

## 게임 원본 연출을 쓰는 방법 (2026-12-23, IL로 확인. 게임 안 확인 전)

- 착륙: 자리에 부양선을 짓고 곧바로 `GravshipUtility.GenerateGravship`으로 들어 올린 뒤 `WorldComponent_GravshipController.InitiateLanding`. 이 메서드는 비공개 필드 `landingMarker`의 칸 목록을 써서 직접 채움. 카메라 크기 `zoomRange`도 원본은 이륙 때만 정하므로 직접 채움(안 채우면 0이라 화면이 검어짐).
- 이륙: `InitiateTakeoff`. 원본은 끝날 때(`TakeoffEnded`) `GravshipUtility.AbandonMap`으로 **출발한 맵을 버림** → `Patch_GravshipController_TakeoffEnded`가 해적 부양선이면 원본을 건너뛰고 연출 정리만 함. 이 패치를 빼면 정착지 맵이 사라짐.
- `LandingEnded`: `launchInfo.doNegativeOutcome = false`로 착륙 사고를 막고, `Scenario.PostGravshipLanded`(기계 군단 추적 시나리오)도 막음.
- `CompGravshipFacility.CanBeActive`는 플레이어 엔진만 찾으므로 해적 추진기에 한해 켜 줌(분사 불꽃).
- 엔진 Def를 따로 둔 이유: 게임이 `ThingDefOf.GravEngine`으로 플레이어의 부양선 보유 여부를 판단함(퀘스트, 건설 범위 등).

## 다른 코드에 바꾼 것

- 엔딩 중 교체 후보에서 제외: 습격 XML `allowDuringEnding` false.
- `Patches/Compat_VanillaGravshipExpanded.cs`: Vanilla Gravship Expanded 호환. 그 모드의 `GravshipHelper.GravEngineDefs`(Building_GravEngine 계열 Def 전부, readonly)를 읽는 메서드 7개를 트랜스파일러로 바꿔 해적 엔진을 뺀 목록을 읽게 함. 안 빼면 `GravEngineTracker.GetGravEngine_ListerThings`가 해적 엔진의 null `minifiedDef`로 `ThingsOfDef`를 불러 매 틱 예외.
- 같은 파일 `Compat_VanillaGravshipExpanded_PirateShip`: 해적 부양선이면 VGE의 `WorldComponent_GravshipController_LandingEnded_Patch`(Prefix·Postfix, `TryTriggerLaunchBoon` 예외), `..._TakeoffEnded_Patch.Prefix`(떠난 맵 남기기/버리기), `..._InitiateTakeoff_Patch.Postfix`(기분 삭제)를 건너뜀.
