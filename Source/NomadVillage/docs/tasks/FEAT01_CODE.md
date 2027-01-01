# 1단계 코드 위치

`Source/NomadVillage/`

| 파일 | 클래스와 주요 메서드 |
|---|---|
| NomadVillageMod.cs | `NomadVillageSettings`, `NomadVillageMod`(설정 창), `GameComponent_NomadVillage`(`ScheduleNext`, `TakeShelter`, `CancelShelter`, `ShelterTick`), `NomadGroup`(`Returning`) |
| NomadArrival.cs | `NomadArrival`(`CanSettle`, `HasPlants`, `TryRequest`, `TryArrive`, `TryComeBack`, `Refresh`, `AddAnimals`, `AddMilkers`, `LoadMaterials`), `ChoiceLetter_NomadRequest`, `Patch_WorldPawns_PassToWorld` |
| Village.cs | `Lot`(`Inside`, `Walls`: 게르 모양), `PlanItem`, `MapComponent_NomadVillage`, `Village`(`MakePlan`, `Check`, `RoofFinished`, `Claim`, `Abandon`, `Keep`), `VillageLayout`(`TryFind`, `TryAddStore`) |
| LordJob_NomadVillage.cs | `LordJob_NomadVillage`(`UpdatePhase` 단계, `UpdateThreat`·`RushTick` 피신, `UpdateRobbery` 창고 도난, `UpdatePoison` 독, `UpdateFood` 식량 없음, `StoreAll`, `ThingToPack`, `RejoinRecovered`, `CanTame`·`CanTameSmall`·`IsCatch`, `NeedsHay`, `ToSlaughter`, `FeedHay`), `LordToil_NomadCamp`/`Exit`/`Assault`, `Trigger_NomadTargeted`/`Arrested`, `Patch_Building_Door_PawnCanOpen`, `Patch_Building_Door_StoreLocked`, `Patch_Thing_Kill_StoreBroken`, `Patch_ResourceCounter_ShouldCount`, `Patch_Building_ClaimableBy` |
| JobGivers_Nomad.cs | 사람: `JobGiver_NomadRally`, `Fight`, `Urgent`, `Exit`, `Eat`, `Sleep`, `TendHerd`, `Gather`, `Husbandry`(도축·길들이기·건초), `Camp`. 가축: `JobGiver_HerdMove`, `Graze`, `Rest`, `Wander` |
| JobDrivers_Nomad.cs | `JobDriver_Nomad`와 짐·건설·젖과 털·벌목·채집·사냥·도축·요리·페미컨·건초·길들이기 작업 |
| NomadLife.cs | `JobGiver_NomadHerbs`, `Herding`, `Fireside`와 그 작업. 조건은 `LordJob_NomadVillage`(`AtLeisure`, `WantsHerb`, `HerdSpot`, `TryGetPasture`) |
| NomadCare.cs | `JobGiver_NomadFirefight`, `JobGiver_NomadCare`, `JobDriver_NomadCare`, `JobDriver_NomadRescue` |
| NomadBuff.cs | `Hediff_HerdBond`(`Ensure`, 사람·가축 버프 공용), `Patch_PawnUtility_BodyResourceGrowthSpeed`, `Patch_SkillRecord_Aptitude` |
| NomadUtility.cs | `NomadDefOf`, `NomadUtility`(`Poisoned`, `IsSmall`, `IsGoods`, `WildFood`), `NomadThreat`(`Find`, `TryFindExit`) |
| DebugActions_NomadVillage.cs | 개발자 모드: 허락 묻기, 바로 도착, 짐 싸기 |

Defs: `Build/NomadVillage/1.7/Defs/NomadVillage_Defs.xml` (세력, 편지, 행동 순서 3개, 작업). `NomadVillage_GerWall`은 예전 저장용이며 `MapComponent_NomadVillage.FinalizeInit`이 나무 벽으로 바꿉니다.

## 확인한 게임 코드
- `Building_Door.PawnCanOpen`: 울타리에 막히는 가축은 문을 못 엽니다. 길찾기(`PathUtility.GetDoorCost`)와 구역 연결(`Region.Allows`)도 이것을 따르므로 이 메서드만 패치합니다. `LordJob.CanOpenAnyDoor`는 플레이어 문까지 열어 쓰지 않습니다.
- `CompHasGatherableBodyResource.Gathered`: 젖과 털을 바닥에 떨어뜨리므로 `fullness`를 직접 비우고 소지품에 넣습니다.
- `JobGiver_GetRest.TryGiveJob`: 피곤하지 않아도 재우므로 `JobGiver_HerdRest`가 먼저 거릅니다.
- `JobDriver_Goto`: `exitMapOnArrival`이면 맵 가장자리 칸에서 나갑니다. `Kidnap` 작업은 같은 세력이면 데리고 나갑니다.
- `GenHostility.IsActiveThreatTo(target, faction, excludesHiveDefenders, canBeFogged)`
- `JobDriver_Ingest.TryMakePreToilReservations`: 소지품의 음식도 예약합니다. 동료가 예약한 음식은 나눠 받지 않습니다(`JobGiver_NomadEat.Best`).
- `PawnUtility.BodyResourceGrowthSpeed`: `CompHasGatherableBodyResource.CompTick`이 젖·털이 차는 속도에 곱합니다. 배고프면 느려집니다.
- `SkillRecord.Aptitude`: `HediffDef.aptitudes`는 Anomaly가 켜져 있을 때만 셉니다. 꺼져 있으면 패치가 더합니다.
- `ResourceCounter.UpdateResourceCounts`: 선반의 주인을 가리지 않고 셉니다. `StoreUtility.TryFindBestBetterStoreCellFor`는 주인이 다른 선반을 건너뜁니다.
- `BiomeDef.plantDensity` × `Tile.PlantDensityFactor`: 땅의 식물 밀도. `WildPlantSpawner`의 희망 식물 수는 비옥도에 따라 크게 달라져 기준으로 쓰지 않습니다.
- `GameCondition_ToxicFallout`: 유독성 낙진(`ToxicFallout`)과 독성 분출기(`ToxicSpewer`)가 함께 쓰는 클래스. 산성 안개(`NoxiousHaze`)는 다른 클래스입니다.
- `JobGiver_Wander`: `wanderRadius`가 12를 넘으면 경고를 냅니다.
- `ReservationManager.CanReserveStack`: 더미에서 남이 예약하지 않은 개수. 여럿이 나눠 집는 음식은 이만큼까지만 예약합니다(`JobGiver_NomadEat.Unclaimed`).
