# FEAT01 코드 위치

> 경로는 `Source/AnimaPilgrims/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `AnimaPilgrimsMod.cs` | `AnimaPilgrimsMod`, `AnimaPilgrimsSettings`, `GameComponent_AnimaPilgrims` | 설정 창, 지난 방문 뒤 간격마다 방문 발생(`GameComponentTick`, `Notify_Visited`, 간격 비율 `NextVisitFactor`·`FirstVisitFactor`) |
| `DebugActions_AnimaPilgrims.cs` | `DebugActions_AnimaPilgrims` | 개발자 모드에서 방문 호출(`VisitNow`) |
| `PilgrimUtility.cs` | `PilgrimUtility`, `PlanItem`, `PilgrimHouse`, `MapComponent_PilgrimHouse`(마지막 집·나무 위치 저장), `PilgrimDefOf` | `TryFire`, `GetFaction`, `SetPlayerRelation`, 음식 판정, 집터 찾기(`TryFindSite`), 저장된 집 자리(`TryFindRemembered`), 이전 집 찾기(`TryFindExisting`), 인원에 맞추고 나무 영향 범위 피하기(`TryFit`, `Fits`, `MinTreeDistance`)·이어 짓기(`MarkExisting`), 설계(`MakePlan`), 덤불 판정(`IsForageBush`), 사상(`EnsureIdeo`), 새 순례자 이종족(`RandomXenotype`), 전투 못 하는 이종족(`Pacifist`, 병종 `AnimaPilgrims_Pacifist`) |
| `IncidentWorker_AnimaPilgrims.cs` | `IncidentWorker_AnimaPilgrims` | 인원 계산, 순례자·머팔로 생성(`MakeCarriers`), 도착 편지 |
| `LordJob_AnimaPilgrims.cs` | `LordJob_AnimaPilgrims`, `LordToil_PilgrimCamp`, `LordToil_PilgrimAssault`, `LordToil_PilgrimTravel`, `LordToil_PilgrimDefend`, `Trigger_PilgrimTargeted`(직접 겨눈 공격만 반격), `Trigger_PilgrimArrested` | 방문 전체 진행. 메서드는 아래 목록 |
| `PilgrimCeremony.cs` | `PilgrimCeremony` | 의식 연출(`Tick`, `Finish`), 진행자·참석자 자리(`SpeakerSpot`, `AttendJob`) |
| `PilgrimDefense.cs` | `PilgrimGear`, `Hediff_AnimaBlessing`, `JobGiver_PilgrimFight`(전투 못 하는 사람 제외), `JobGiver_PilgrimRally`, `JobGiver_PilgrimFirefight`, `JobGiver_PilgrimCare`(`animals`로 순례자용·동물용 구분), `JobDriver_PilgrimCare`, `JobDriver_PilgrimRescue` | 전투력·가호, 집결과 동료 돕기, 불 끄기, 치료와 옮기기 |
| `JobGivers_Pilgrim.cs` | `JobGiver_Pilgrim*`, `JobGiver_CarrierGraze`·`JobGiver_CarrierWander`·`JobGiver_CarrierRest`(머팔로, 집 안 제외) | 할 일 고르기. 식사 챙기기·요리·줍기는 `JobGiver_PilgrimEat`의 `TakeMealJob`, `CookJob`, `PickUpJob`. 집 수리·재건설은 `JobGiver_PilgrimCamp.RepairJob`, 청소는 `CleanJob` |
| `JobDrivers_Pilgrim.cs` | `JobDriver_Pilgrim*` | 짐 내리기, 짓기, 청소(`JobDriver_PilgrimClean`), 침낭, 채집, 사냥(집 앞으로 운반), 도축(`JobDriver_PilgrimButcher`), 줍기(`JobDriver_PilgrimPickUp`), 집에 모으기(`JobDriver_PilgrimStore`), 요리, 기도, 의식 |

이야기·5번째 의식 쪽은 [FEAT02_CODE.md](FEAT02_CODE.md), 무덤은 [FEAT03_CODE.md](FEAT03_CODE.md).

Def: `Build/AnimaPilgrims/1.7/Defs/AnimaPilgrims_Defs.xml`

## `LordJob_AnimaPilgrims` 주요 메서드

- 진행: 단계(`UpdatePhase`), 영혼잔디(`GrowGrass`), 의식(`CompleteRitual`), 구경 보너스(`GiveWatchedThoughts`), 결격 판정(`CanDo`), 작업 중단(`StopJob`)
- 집: 옛 집 차지(`ClaimHouse`), 자리 기억(`RememberHouse`), 수리·재건설(`CheckHouse`, `DamagedParts`, `SpotFree`, `HasRepairMaterials`, `RepairWoodFor`, `LeatherFor`), 청소할 것(`Dirt`)
- 침낭: 소유권 비우기(`FreeOldBeds`), 채우기(`FillBeds`), 만들기(`MissingBeds`, `MakeBed`), 필요한 자리(`NeedsBed`), 집 안 바닥 잠자리(`FloorSpot`)
- 문·머팔로: 문 열어 두기(`PropDoors`), 집 밖으로 내보내기(`SendCarriersOut`, `TryFindSpotOutside`)
- 식량: 집 안 식량(`Pantry`, `PantryCell`, `PutInPantry`, `NutritionPerPerson`), 바닥 음식(`FoodOnGround`), 도축할 사냥감(`GameToButcher`), 금지해 둔 가죽(`DropLeather`, `Keep`), 굶주림 편지(`AskForFood`, 환경 판정은 `JobGiver_PilgrimGather.AnyFoodAround`)
- 전투: 경계(`UpdateAlarm`, `Notify_Harmed`), 단체 지원 대상(`Front`), 이동 중 반격(`RoadTick`, `Notify_RoadHarmed`), 반격(`Retaliate`), 폭발물 사망 세기와 후퇴(`Notify_BlastCheck`, `Notify_PilgrimDied`, `LordJobTick`), 소방 범위·호출(`NearCamp`, `UpdateFire`)
- 부상자: 회복자 복귀(`RejoinRecovered`), 떠날 때 업기(`Retreating`, `FallenFor`, `CallForFallen`)

## Harmony 패치 (`LordJob_AnimaPilgrims.cs`)

- `Building.ClaimableBy` Postfix: 순례자가 있는 동안 집 전체(순례자 세력 건물) 점거 막기. 게임의 점거·분리·철거 명령이 모두 이 메서드로 판정함.
- `Plant.PlantCollected` Prefix: 플레이어가 숭배 중인 영혼나무를 베면 반격.
- `Thing.Kill` Prefix: 플레이어가 무기로 영혼나무를 부수면 반격.
- `Pawn.PostApplyDamage` Postfix, `Pawn.Kill` Prefix·Postfix: 정착민의 폭발물에 다치거나 죽은 순례자 기록.
- `JobGiver_ExitMap.TryGiveJob` Postfix: 맵을 떠나는 순례자에게 쓰러진 동료를 업고 나가는 작업(`JobDefOf.Kidnap`)을 준다.
- `Building_Door.PawnCanOpen` Postfix: 집 안에 있는 순례자의 머팔로가 문을 열고 나올 수 있게 한다.

## 확인한 게임 코드 (IL)

- `CompPsylinkable.FinishLinkingRitual(pawn, plantsToKeep)`: 필요한 수만큼 영혼잔디를 없애고 `ChangePsylinkLevel` 호출.
- `CompSpawnSubplant.AddProgress(1f, true)`: 잔디를 바로 자라게 함(`MeditationPlantGrowthOffset` 반영).
- `Lord.Notify_PawnDamaged` / `Notify_PawnAttemptArrested`: `PawnDamaged` / `PawnArrestAttempted` 신호로 전환 검사.
- `DamageInfo.IntendedTarget`: 총알·근접·폭발 모두 겨눈 대상을 담음. 바닥을 겨눈 폭발과 불(`Fire.DoFireDamage`)은 비어 있음.
- `Lord.SetJob`: 세력이 `autoFlee`면 도망 단계를 자동으로 붙임. 기준은 `attackersDownPercentageRangeForAutoFlee`(기본 0.4~0.7). `LordJob.AddFleeToil`이 false면 붙이지 않음.
- `Faction.Notify_MemberTookDamage`: 직접 적대로 바꾸는 길은 `factionHostileOnHarmByPlayer`일 때뿐이라, 적대 전환은 모드가 `SetRelationDirect`로 한다.
- `FactionIdeosTracker.ChooseOrGenerateIdeo(parms)`: `fixedIdeo`면 재사용 없이 새 고정 사상을 만들고 `IdeoManager`에 추가.
- `Pawn_IdeoTracker.SetIdeo`: 플레이어 세력이 아니면 정착민 쪽 처리는 건너뜀.
- `TendUtility.DoTend(doctor, patient, medicine)`: 약 없이도 됨. 약은 1개씩 줄고 다 쓰면 없앰. 바닥에 없는(소지품) 약도 됨.
- `JobGiver_FightFiresNearPoint`: 게임 내부 전용(internal)이라 모드에서 쓸 수 없음. `JobDefOf.BeatFire`만 사용.
- `RestUtility.IsValidBedFor`: 침대 세력과 폰 세력을 비교함. 떠난 폰이 주인으로 남아 있으면 다른 폰이 쓰지 못함(저장파일로 확인).
- `Lord.ExposeData_StateGraph`: 단계와 전환 조건을 순서 번호로 저장함. 새 단계·전환은 맨 뒤에 추가해야 기존 저장파일이 맞음.
- `MeditationUtility.CountsAsArtificialBuilding`: 세력이 없는 건물은 세지 않음. 반경은 `FocusStrengthOffset_ArtificialBuildings.radius`(영혼나무 27.9).
- `JobDriver_Repair`(`JobDefOf.Repair`): 세력을 가리지 않고 재료를 쓰지 않음. `RepairUtility.PawnCanRepairEver`는 폰과 건물의 세력이 같아야 참.
- `JobGiver_ExitMapBest`·`JobGiver_ExitMapPanic`: `JobGiver_ExitMap.TryGiveJob`을 그대로 씀. `Pawn.ExitMap`은 업은 사람이 같은 세력이면 납치가 아니라 함께 내보냄.
- `PawnGenerator.XenotypesAvailableFor`: 세력·사상·병종의 `xenotypeSet`만 봄. 셋 다 없으면 기본 인간. `PawnGenerationRequest.forcedXenotype`이 우선.
- `Building_Door.PawnCanOpen`: 방목 동물(`Pawn.FenceBlocked`, 머팔로 포함)은 끌려갈 때 말고는 `roamerCanOpen`이 아닌 문을 열지 못함. `holdOpenInt`가 켜진 열린 문은 누구나 지나감(`FreePassage`).
- `PawnKindDef.requiredWorkTags`: 부족 병종은 `Violent`. `GeneDef.disabledWorkTags`와 겹치면 `GeneratePawn`이 120번 시도 뒤 `NullReferenceException`.
- `GeneticDrugNeed`: 하루 0.2씩 올라 12(60일)에 사망. 약물 의존 해소는 `Gene_ChemicalDependency.Reset`(코드: `PilgrimStory.SatisfyDependencies`).
- `LordToil_PanicFlee`: 큰 피해로 도망할 때의 단계. 모드의 출발·후퇴 전환을 거치지 않아 `AbandonHouse`가 불리지 않음.
- `Lord.AddPawn`: 임무만 바꾸고 하던 작업은 멈추지 않음.
