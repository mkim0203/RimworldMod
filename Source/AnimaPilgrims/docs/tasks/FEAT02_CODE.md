# FEAT02 코드 위치

> 경로는 `Source/AnimaPilgrims/` 기준. 방문 기본 동작은 [FEAT01_CODE.md](FEAT01_CODE.md).

| 파일 | 클래스 | 역할 |
|---|---|---|
| `PilgrimStory.cs` | `PilgrimStory`, `PilgrimRecord` | 무리 명단과 장로(`StartVisit`, `Join`, `Refresh`), 쫓는 해적 고르기(`Hunters`), 이야기 단계(`Tell`, `LeadFinalRitual`, `CompleteChapter`), 새 무리(`NewGroup`), 예지몽(`TryForesee`), 옛 저장파일 이어받기(`AdoptPresent`), 와 있는 장로에게 복장 입히기(`DressPresent`), 저장된 4번째 편지 고치기(`RepairLetters`). `GameComponent_AnimaPilgrims.story`에 저장, `PilgrimStory.Current`로 접근 |
| `PilgrimHunters.cs` | `PilgrimHunters`, `LordJob_PilgrimHunters`, `LordToil_HuntersChase`, `LordToil_HuntersBurn`, `JobGiver_HuntersFight`, `JobGiver_HuntersAdvance`, `JobDriver_BurnTree` | 쫓아온 해적: 도착(`TryArrive`), 단계 판단과 나무 피해(`HuntTick`), 상대 고르기(`ExtraTargetValidator`), 순례자에게 가기·나무 태우기 |
| `ChoiceLetter_PilgrimJoin.cs` | `ChoiceLetter_PilgrimJoin` | 합류 요청 편지(`Send`) |
| `PilgrimCeremony.cs` | `PilgrimCeremony` | 마지막 의식 연출(`FinaleTick`), 장로가 사라지는 효과(`Vanish`, `VanishEffect`) |
| `PilgrimSky.cs` | `WeatherEvent_PilgrimSky` | 마지막 의식의 어두운 하늘, 빛기둥, 섬광(저장되지 않음) |
| `JobDrivers_Pilgrim.cs` | `JobDriver_PilgrimRitual` | 마지막 의식 4시간, 장로가 떠오름(`Ascent`, `ForcedBodyOffset`) |
| `JobGivers_Pilgrim.cs` | `JobGiver_PilgrimFinale` | 장로가 싸움보다 의식을 먼저 하게 함 |
| `LordJob_AnimaPilgrims.cs` | `LordJob_AnimaPilgrims` | 마지막 의식: 해적 예고(`FinaleDue`, `SendOmen`), 시작(`StartRitual`, `IsNight`), 해적 부르기(`CampTick`), 실패(`UpdatePhase`, `GiveUp`), 나무 곁 지키기(`Mourning`), 본 정착민 기분(`GiveWitnessThoughts`) |
| `DebugActions_AnimaPilgrims.cs` | `HuntersNow`, `FinaleNow`, `OmenNow` | 개발자 모드에서 해적 호출, 마지막 의식 시작, 해적 예고부터 시작 |
| `IncidentWorker_AnimaPilgrims.cs` | `IncidentWorker_AnimaPilgrims` | 돌아온 사람 먼저, 모자란 자리는 새로 생성. 도착 편지 구분 |
| `PilgrimDefense.cs` | `PilgrimGear.Refresh`, `PilgrimGear.DressGroup` | 돌아온 사람의 상처·욕구·소지품·무기 정리, 장로 복장(`DressElder`, `RemoveElderGarb`) |
| `LordJob_AnimaPilgrims.cs` | `LordJob_AnimaPilgrims` | 이야기 시점(`StoryTick`, `TellStory`), 기도 거부(`Doubts`), 해적이 올 때(`HuntTick`), 장로 사라짐(`VanishSoon`, `Vanish`), 보상(`CompleteRitual`), 공격받음 기록(`BecomeHostile`) |
| `LordJob_AnimaPilgrims.cs` | `LordJob_AnimaPilgrims` | 의식 진행자 = 장로(`BestRitualist`, `PickRitualist`, 이어받기는 `PilgrimStory.Succeed`), 빛 띄우기(`NeedsLight`, `CastLight`) |
| `PilgrimDefense.cs`, `JobGivers_Pilgrim.cs`, `JobDrivers_Pilgrim.cs` | `PilgrimGear.GivePinhole`, `JobGiver_PilgrimPray.LightJob`, `JobDriver_PilgrimLight` | 빛의 바늘구멍 배우기와 쓰기 |

문구: `Build/AnimaPilgrims/Languages/*/Keyed/AnimaPilgrims.xml`의 `Return*`, `Story{단계}*`, `Reward{단계}`, `Foresight*`, `Hunters*`, `Join*`. 두 번째 무리부터는 `Story{단계}TextAgain`.
Def: `AnimaPilgrims_Defs.xml`의 `AnimaPilgrims_Chase`, `AnimaPilgrims_BurnTree`, `AnimaPilgrims_JoinLetter`.

## Harmony 패치 (`PilgrimStory.cs`)

- `WorldPawns.PassToWorld` Prefix: 명단에 있는 순례자는 `KeepForever`로 남긴다.
- `Storyteller.TryFire` Prefix: 예지몽이 있으면 첫 습격(`IncidentWorker_RaidEnemy` 계열)을 하루 뒤로 대기열에 넣고 편지를 보낸다.

문구와 Def(마지막 의식): `Finale*`, `AnimaPilgrims_Finale`(JobDef), `AnimaPilgrims_WitnessedAscension`(ThoughtDef).

## 확인한 게임 코드 (IL)

- `Hediff_Psylink.TryGiveAbilityOfLevel`: 그 단계의 초능력이 이미 있으면 무작위로 주지 않음. `SolarPinhole`은 5일 유지.
- `Pawn_DrawTracker.get_DrawPos`: `JobDriver.ForcedBodyOffset`를 더해 그림 위치만 옮긴다.
- `SkyManager.CurrentSkyTarget`: 진행 중인 `WeatherEvent`의 `SkyTarget`을 `SkyTargetLerpFactor`만큼 섞는다. `WeatherManager.ExposeData`는 이벤트를 저장하지 않는다.
- `JobDriver.TryActuallyStartNextToil`: `ticksLeftThisToil`을 정한 뒤 `initAction`을 부르므로 거기서 시간을 바꿀 수 있다.
- `Pawn_JobTracker.Notify_DamageTaken`: `JobDef.checkOverrideOnDamage`가 `Never`면 맞아도 작업을 바꾸지 않는다.

- `Dialog_NodeTreeWithFactionInfo`: 편지의 `relatedFaction`이 플레이어 세력이면 그릴 때마다 오류가 난다. 정착민이 주인공인 편지에는 세력을 넣지 않는다.
- `Lord.SetJob`: 세력이 `autoFlee`면 도망 단계를 자동으로 붙임. `LordJob.AddFleeToil`이 false면 붙이지 않음.
- `JobGiver_AIFightEnemy.ExtraTargetValidator`: 공격 대상을 거르는 곳(재정의 가능).
- `Plant_TreeAnima`: Flammability 0(불이 붙지 않음), 체력 400.
- `RecruitUtility.Recruit(pawn, faction, recruiter)`: 세력을 바꿔 합류시킴.
- `WorldPawns.PassToWorld(pawn, KeepForever)`: `pawnsForcefullyKeptAsWorldPawns`에 넣음. `RemovePawn`이 다시 뺌.
- `HealthUtility.HealNonPermanentInjuriesAndRestoreLegs`: 흉터는 남기고 상처를 지우며, 걷는 데 필요한 다리를 되돌림.
- `PawnApparelGenerator.GenerateStartingApparelFor`: 입은 옷을 모두 없애고 새로 만듦.
- `Pawn_ApparelTracker.Wear(옷, dropReplacedApparel: false)`: 겹치는 옷을 벗기기만 하고 없애지는 않음.
- `Storyteller.TryFire(fi, queued)`: `CanFireNow` → `TryExecute` → `StoryState.Notify_IncidentFired`. 대기열(`IncidentQueue`)도 같은 메서드를 씀.
