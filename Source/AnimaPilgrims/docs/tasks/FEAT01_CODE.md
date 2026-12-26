# FEAT01 코드 위치

> 경로는 `Source/AnimaPilgrims/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `AnimaPilgrimsMod.cs` | `AnimaPilgrimsMod`, `AnimaPilgrimsSettings`, `GameComponent_AnimaPilgrims` | 설정 창, 주기마다 1회 방문 발생(`GameComponentTick`) |
| `DebugActions_AnimaPilgrims.cs` | `DebugActions_AnimaPilgrims` | 개발자 모드에서 방문 호출(`VisitNow`) |
| `PilgrimUtility.cs` | `PilgrimUtility`, `PlanItem`, `PilgrimHouse`, `PilgrimDefOf` | `TryFire`, `GetFaction`, `SetPlayerRelation`, 음식 판정, 집터 찾기(`TryFindSite`), 이전 집 찾기(`TryFindExisting`)·이어 짓기(`MarkExisting`), 설계(`MakePlan`), 덤불 판정(`IsForageBush`), 사상(`EnsureIdeo`) |
| `IncidentWorker_AnimaPilgrims.cs` | `IncidentWorker_AnimaPilgrims` | 인원 계산, 순례자·머팔로 생성(`MakeCarriers`), 도착 편지 |
| `LordJob_AnimaPilgrims.cs` | `LordJob_AnimaPilgrims`, `LordToil_PilgrimCamp`, `LordToil_PilgrimAssault`, `LordToil_PilgrimTravel`, `LordToil_PilgrimDefend`, `Trigger_PilgrimArrested` | 단계 진행(`UpdatePhase`), 영혼잔디(`GrowGrass`), 의식(`CompleteRitual`), 구경 보너스(`GiveWatchedThoughts`), 반격(`Retaliate`), 옛 집 차지(`ClaimHouse`), 침낭 소유권 비우기(`FreeOldBeds`), 이동 중 반격(`RoadTick`, `Notify_RoadHarmed`), 경계(`UpdateAlarm`, `Notify_Harmed`), 회복자 복귀(`RejoinRecovered`), 소방 범위·호출(`NearCamp`, `UpdateFire`), 도축할 사냥감(`GameToButcher`), 단체 지원 대상(`Front`), 집 안 식량(`Pantry`, `PantryCell`, `PutInPantry`, `NutritionPerPerson`), 바닥 음식(`FoodOnGround`), 작업 중단(`StopJob`), 저장 |
| `PilgrimCeremony.cs` | `PilgrimCeremony` | 의식 연출(`Tick`, `Finish`), 진행자·참석자 자리(`SpeakerSpot`, `AttendJob`) |
| `PilgrimDefense.cs` | `PilgrimGear`, `Hediff_AnimaBlessing`, `JobGiver_PilgrimRally`, `JobGiver_PilgrimFirefight`, `JobGiver_PilgrimCare`(`animals`로 순례자용·동물용 구분), `JobDriver_PilgrimCare`, `JobDriver_PilgrimRescue` | 전투력·가호, 집결과 동료 돕기, 불 끄기, 치료와 옮기기 |
| `JobGivers_Pilgrim.cs` | `JobGiver_Pilgrim*`, `JobGiver_CarrierGraze` | 할 일 고르기. 식사 챙기기·요리·줍기는 `JobGiver_PilgrimEat`의 `TakeMealJob`, `CookJob`, `PickUpJob` |
| `JobDrivers_Pilgrim.cs` | `JobDriver_Pilgrim*` | 짐 내리기, 짓기, 침낭, 채집, 사냥(집 앞으로 운반), 도축(`JobDriver_PilgrimButcher`), 줍기(`JobDriver_PilgrimPickUp`), 집에 모으기(`JobDriver_PilgrimStore`), 요리, 기도, 의식 |

Def: `Build/AnimaPilgrims/1.7/Defs/AnimaPilgrims_Defs.xml`

## Harmony 패치 (`LordJob_AnimaPilgrims.cs`)

- `Building.ClaimableBy` Postfix: 순례자가 있는 동안 집 전체(순례자 세력 건물) 점거 막기. 게임의 점거·분리·철거 명령이 모두 이 메서드로 판정함.
- `Plant.PlantCollected` Prefix: 플레이어가 숭배 중인 영혼나무를 베면 반격.
- `Thing.Kill` Prefix: 플레이어가 무기로 영혼나무를 부수면 반격.

## 확인한 게임 코드 (IL)

- `CompPsylinkable.FinishLinkingRitual(pawn, plantsToKeep)`: 필요한 수만큼 영혼잔디를 없애고 `ChangePsylinkLevel` 호출.
- `CompSpawnSubplant.AddProgress(1f, true)`: 잔디를 바로 자라게 함(`MeditationPlantGrowthOffset` 반영).
- `Lord.Notify_PawnDamaged` / `Notify_PawnAttemptArrested`: `PawnDamaged` / `PawnArrestAttempted` 신호로 전환 검사.
- `Faction.Notify_MemberTookDamage`: 직접 적대로 바꾸는 길은 `factionHostileOnHarmByPlayer`일 때뿐이라, 적대 전환은 모드가 `SetRelationDirect`로 한다.
- `FactionIdeosTracker.ChooseOrGenerateIdeo(parms)`: `fixedIdeo`면 재사용 없이 새 고정 사상을 만들고 `IdeoManager`에 추가.
- `Pawn_IdeoTracker.SetIdeo`: 플레이어 세력이 아니면 정착민 쪽 처리는 건너뜀.
- `TendUtility.DoTend(doctor, patient, medicine)`: 약 없이도 됨. 약은 1개씩 줄고 다 쓰면 없앰. 바닥에 없는(소지품) 약도 됨.
- `JobGiver_FightFiresNearPoint`: 게임 내부 전용(internal)이라 모드에서 쓸 수 없음. `JobDefOf.BeatFire`만 사용.
- `RestUtility.IsValidBedFor`: 침대 세력과 폰 세력을 비교함. 떠난 폰이 주인으로 남아 있으면 다른 폰이 쓰지 못함(저장파일로 확인).
- `Lord.ExposeData_StateGraph`: 단계와 전환 조건을 순서 번호로 저장함. 새 단계·전환은 맨 뒤에 추가해야 기존 저장파일이 맞음.
- `Lord.AddPawn`: 임무만 바꾸고 하던 작업은 멈추지 않음.