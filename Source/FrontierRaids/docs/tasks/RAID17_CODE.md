# 습격 17 코드 위치: 포탑 디펜스

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

바닐라 공성(`LordJob_Siege`)을 쓰면서 설계도만 포탑 방어선으로 바꾸는 구조입니다. 재료는 게임이 설계도 비용만큼 떨어뜨립니다.

- `Raids/IncidentWorker_RaidTurretDefense.cs`
  - `TryExecuteWorker`: 세력(`canSiege`), 전략 `Siege`, 진입 `EdgeDrop`. 실행 중 `makingTurretSiege`를 켬. 로드는 `MakeLords`에서 생기므로 실행 뒤에 로드를 찾아 `RaidPawnTask_TurretDefense`와 호위(`AddGuard`)를 등록하고 고급 부품을 떨어뜨림.
  - `GetLetterText`: 바닐라 공성 문장을 지움.
  - `GenerateRaidPawns`(`replaceGenerator`): 건설 담당 2~5명(`ChooseOptions` + `GenerateFromOption`, 최대 4번 다시 고름) + `GenerateGuards`(습격 16의 `GenerateFighters`/`GenerateSingleFighter`). `FirstGuardPointsFactor`, `ReinforceGuardPointsFactor`.
  - `ApplyRaidEffect`: Anomaly가 있으면 `Apparel_PackTurret`을 소지품에.
  - 배치: `GeneratorOffsets`, `TurretOffsets`, `ConduitOffsets`, `PlaceStageBlueprints`(포탑 → 전선 → 모래주머니), `TryPlace`(못 놓는 칸은 건너뜀).
- 공성 패치
  - `Patch_RaidStrategyWorker_Siege_MakeLordJob`: `LordJob_Siege`를 `LordJob_TurretSiege`로 바꿈.
  - `Patch_LordToil_Siege_Init`: 습격 17 로드면 `desiredBuilderFraction = 1`(전원 건설)로 하고 중심을 작업에 넣음(작업이 없으면 새로 만듦).
  - `Patch_SiegeBlueprintPlacer_PlaceBlueprints`: 바닐라 박격포 대신 0단계 설계도.
  - `Patch_LordToil_Siege_GuardNotBuilder`(`CanBeBuilder`), `Patch_LordToil_Siege_GuardPost`(`SetAsDefender`): 호위는 건설에서 빼고 자기 자리를 지키게 함.
- `RaidPawnTask_TurretDefense.cs`
  - `RaidPawnTask_TurretDefense`(120틱마다): `DeployTurretPacks` → 발전기 놓기(`GeneratorOffsets`, 막혔으면 `CanPutGenerator`인 중심 4칸 안 칸) → `Resupply`(+ `DropReinforcements`) → `Retreat`(`MinifyUtility.MakeMinified`, `LordJob_ExitMapBest`). `Finish`: 중심 9칸 안 청사진 제거.
  - `LordJob_TurretSiege`: 공성 → 돌격 전환을 지움. `AddGuard`, `IsGuard`, `PostFor`(자리 정하기), 저장 `turretGuards`.
- Def: `FrontierRaid_TurretDefense`. 번역 키 `FrontierRaids_TurretDefenseResupply`, `FrontierRaids_TurretDefenseRetreat`.

## 주의

- 발전기를 매립 전선 위에 놓으면 '같은 칸에 전력망 둘' 경고가 남 → 전선 줄 옆에 놓음.
- 이동 중 공격받으면 바닐라가 잠시 `LordToil_DefendPoint`로 바꿈. 이것을 공성 실패로 보면 박격포가 지어지므로, `LordToil_ExitMap`이 아니면 기다림.
- 발전기 3기 1200W, 포탑 12기 960W. 미니 포탑은 6칸 안 전선에 자동 연결.

## 확인한 게임 동작

- `LordToil_Siege.UpdateAllDuties`가 500틱마다 임무를 다시 줌. 바닐라 `baseRadius`는 인원과 상관없이 항상 14.
- `PawnDuty.wanderRadius`가 있으면 `JobGiver_Wander`가 XML 값 대신 씀.
- `Siege`의 `pointsFactorCurve`는 0.80~0.65. 호위대는 줄이기 전 점수(`raidPoints`)로 계산.
