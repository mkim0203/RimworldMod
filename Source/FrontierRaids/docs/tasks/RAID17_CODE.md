# 습격 17 코드 — 포탑 디펜스

- `Raids/IncidentWorker_RaidTurretDefense.cs`
  - `TryExecuteWorker`: 세력(`canSiege`) 결정, 전략 `Siege`, 진입 `EdgeDrop`. 실행 중 `makingTurretSiege`를 켬. 실행 뒤 로드를 찾아 `RaidPawnTask_TurretDefense` 등록, 고급 부품 1개 드롭(로드는 `PostProcessSpawnedPawns` 다음 `MakeLords`에서 생기므로 `ApplyRaidEffect`에서는 폰만 기억).
  - `GetLetterText`: 기본 편지에서 `"\n\n" + raidStrategy.arrivalTextEnemy`(바닐라 공성 문장)를 지움.
  - `GenerateRaidPawns`(`replaceGenerator`): 건설·전투 가능한 인간형 2~5명. `ChooseOptions`로 고른 구성 순서대로 인원이 찰 때까지만 `GenerateFromOption`(최대 4번 다시 고름).
  - `ApplyRaidEffect`: Anomaly가 켜져 있으면 습격자마다 `Apparel_PackTurret` 1개를 `inventory`에 넣음.
  - `GeneratorOffsets`, `TurretOffsets`, `ConduitOffsets`, `PlaceStageBlueprints`: 단계별 15×15 배치. 포탑 → 전선 → 포탑마다 둘레 8칸(`GenAdj.AdjacentCells`) 모래주머니(천). `TryPlace`가 놓을 수 없는 칸은 건너뜀.
- `Patch_RaidStrategyWorker_Siege_MakeLordJob`(postfix): `makingTurretSiege`이면 `LordJob_Siege`를 같은 값(faction, siegeSpot, blueprintPoints, `Traverse`)의 `LordJob_TurretSiege`로 바꿈.
- `Patch_LordToil_Siege_Init`: 로드가 `LordJob_TurretSiege`이거나 진행 작업이 있으면 `placingTurretDefense` 켜고, 끝나면 `LordToilData_Siege.desiredBuilderFraction = 1`(전원 건설)로 바꾸고 중심을 작업에 넣음(작업이 없으면 새로 만듦).
- `Patch_SiegeBlueprintPlacer_PlaceBlueprints`: 켜져 있으면 0단계 설계도로 대체(바닐라 박격포·모래주머니 없음).
- `RaidPawnTask_TurretDefense.cs`
  - 120틱마다. 발생(`createdTick`) 1일 뒤 `Retreat`: 놓은 발전기(`generators`, 세이브 참조)를 `MinifyUtility.MakeMinified`로 접어 살아 있는 습격자 인벤토리에 나눠 넣고 `LordJob_ExitMapBest`.
  - 중심 전에는 `LordToil_ExitMap`이 아니면 기다림(이동 중 `LordToil_DefendPoint` 포함). 중심 뒤 공성 상태가 아니면 끝.
  - 0단계 발전기: 건설 담당이 중심 4칸 안에 오거나 2시간 뒤. 그 직전 `DeployTurretPacks`: 소지품 배낭마다 verb의 `defaultProjectile`을 중심 2~6칸 빈 칸으로 `Launch`하고 배낭 소모. 자리는 `GeneratorOffsets`, 막혔으면 `CanPutGenerator`(서 있을 수 있고 건물·설계도·프레임 없음)인 중심 4칸 안 칸.
  - `Resupply`: 발생 후 3시간 × (단계+1)마다, 총 2회. 다음 단계 설계도 + 재료 드롭 포드 + 발전기 바로 놓기 + 메시지.
  - `LordJob_TurretSiege : LordJob_Siege`: `CreateGraph`에서 `LordToil_Siege` → `LordToil_AssaultColony` 전환을 지움(돌격 안 함). 클래스 이름으로 저장.
- `MapComponent_FrontierRaids.Tasks`: 작업 목록 읽기용.
- XML: `FrontierRaid_TurretDefense`(raidNumber 17, Royalty). 번역 키 `FrontierRaids_LetterExtra_FrontierRaid_TurretDefense`, `FrontierRaids_TurretDefenseResupply`, `FrontierRaids_TurretDefenseRetreat`(영문·한글).
- `RaidPawnTask_TurretDefense.Finish`: 작업이 끝날 때 중심 9칸 안의 습격 세력(`raidFaction`, 세이브) `Blueprint`를 `DestroyMode.Cancel`로 제거. 맵은 틱에서 기억한 `lastMap`(없으면 로드의 맵·현재 맵)(2026-12-21).
