# 습격 21 코드 위치: 중력부양선 비상 착지

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidGravship.cs` | `IncidentWorker_RaidGravship` | 세력·모양·자리를 고르고 `BeginLanding` 호출 |
| 〃 | `PirateShipLayout` | 설계도(선체, 문, 엔진, 추진기, 분사 자리). 크기 `Inside`, 가구 `Furnish`(종류 `PirateShipFurniture`, 놓는 곳 `MapComponent_PirateGravship.PlaceIn`) |
| 〃 | `PirateShipSite`, `PirateShipCargo` | 모서리 빈자리 찾기 / 화물 3종과 가치(습격 23도 씀) |
| `MapComponent_PirateGravship.cs` | `MapComponent_PirateGravship` | 진행 상태(저장): 착륙 → 대기 → 수리 → 이륙 / 총공격 / 전멸. 시간 상수. `HeavyLosses`(1/10 피해. 부서진 건물을 세야 하므로 `structure`의 null은 지우지 않음), `HideInterior`(안개), `DetachFloods`(아래), `CanRespondTo`/`RememberAggressor`/`UpdateResponse`(반격 대상) |
| 〃 | `Building_PirateGravEngine` | 해적 중력 엔진 |
| 〃 | `LordJob_PirateGravship`, `LordToil_PirateGravship` | 방어 + 수리 무리. 피격은 `Notify_PawnDamaged` |
| 〃 | `JobGiver_DefendPirateGravship` | 반격. 근접 해적의 거리는 게임이 `PawnDuty.radius`(`DutyRadius`)로 한 번 더 제한 |
| 〃 | `JobGiver_RepairPirateThruster`, `JobDriver_RepairPirateThruster` | 추진기 수리, 이륙 1시간 전 탑승 |
| 〃 | `PirateShipCutscene`와 `Patch_*` | 게임 착륙·이륙 연출 연결(아래) |
| `Patches/Compat_VanillaGravshipExpanded.cs` | `Compat_VanillaGravshipExpanded`, `Compat_VanillaGravshipExpanded_PirateShip` | 그 모드와의 호환(아래) |

- Def: `FrontierRaid_Gravship`(`minColonyWealth` 100000), `1.7/Defs/ThingDefs/FrontierRaids_PirateGravship.xml`, `1.7/Defs/DutyDefs/FrontierRaids_PirateGravshipAI.xml`. 번역 키 `FrontierRaids_Gravship*`.

## 게임 연출을 쓰는 방법

- 착륙: 자리에 짓고 바로 `GravshipUtility.GenerateGravship`으로 들어 올린 뒤 `WorldComponent_GravshipController.InitiateLanding`. 비공개 `landingMarker`의 칸 목록과 카메라 `zoomRange`를 직접 채움(`zoomRange`가 0이면 화면이 검어짐).
- 이륙: `InitiateTakeoff`. 원본은 끝날 때 `GravshipUtility.AbandonMap`으로 **출발한 맵을 버림** → `Patch_GravshipController_TakeoffEnded`가 해적 부양선이면 건너뜀. 이 패치를 빼면 정착지 맵이 사라짐.
- `LandingEnded`: `doNegativeOutcome = false`로 착륙 사고를, `Scenario.PostGravshipLanded`(기계 군단 추적)도 막음.
- `CompGravshipFacility.CanBeActive`는 플레이어 엔진만 찾아서 해적 추진기는 따로 켜 줌(분사 불꽃).
- 엔진 Def를 따로 둔 이유: 게임이 `ThingDefOf.GravEngine`으로 플레이어의 부양선 보유 여부를 판단함.
- 홍수로 잠긴 땅에 착지하면 번지던 홍수가 "Tried to set terrain … to null" 오류를 내므로 `DetachFloods`가 그 칸을 뺌.

## Vanilla Gravship Expanded 호환

- 그 모드의 `GravshipHelper.GravEngineDefs`를 읽는 메서드 7개를 트랜스파일러로 바꿔 해적 엔진을 뺌. 안 빼면 null `minifiedDef`로 매 틱 예외.
- 해적 부양선이면 그 모드의 `LandingEnded`(착륙 결과), `TakeoffEnded` Prefix(맵 남기기/버리기), `InitiateTakeoff` Postfix(기분 삭제)를 건너뜀.
