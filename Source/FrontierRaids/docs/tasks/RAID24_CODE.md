# 습격 24 코드 위치: 굶주린 포식자

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

모두 `Raids/IncidentWorker_RaidFloraDevourers.cs` (코드 이름은 옛 이름 FloraDevourers 그대로)

| 클래스 | 주요 메서드 / 역할 |
|---|---|
| `IncidentWorker_RaidFloraDevourers` | `CanHappenOn`(진공·중복·식물 수), `TryExecuteWorker`, `SpawnDevourer`(떠난 부족민 재사용. 습격 25의 `IncidentWorker_RaidPoachers.FitToReturn`을 함께 씀), `GetOrCreateFaction`(재사용 + 중립으로 되돌림), 인원 상수 `PointsPerPawn`/`MinPawns`/`MaxPawns` |
| `FloraDevourerUtility` | `IsEdible`, `IsCultivated`, `EatTicks`, `FindPlant`(가까운 칸 → 맵 전체), `FindFood`·`IsStealableFood`·`FoodPortion`·`FoodTicks`(정착지 음식) |
| `LordJob_FloraDevourers` | `CreateGraph`, `LordJobTick`(1일 뒤 작물·문 허용, 욕구 채우기, 근접 반격 막기), `NextFood`/`NextPlant`, `OpenSettlement`, `Notify_Attacked`, `WarnIfIndoor`, `CanOpenAnyDoor` |
| `Hediff_DevouringFrenzy` | `ShouldRemove`(사라지는 조건). 수치는 HediffDef |
| `LordToil_FloraDevourers`, `JobGiver_DevourFlora` | 임무 지정·피해 알림, 먹을 것 고르기(음식 → 식물) |
| `JobDriver_DevourPlant`, `JobDriver_DevourFood` | 식물 먹기(`ProvokedSpeed`), 음식 한 끼 먹기 |

- Def: `FrontierRaid_FloraDevourers`, 세력 `FrontierRaids_FloraDevourers`(종족 비율 `xenotypeSet`), `1.7/Defs/HediffDefs/FrontierRaids_FloraDevourer.xml`(`FrontierRaids_DevouringFrenzy`), `1.7/Defs/DutyDefs/FrontierRaids_FloraDevourerAI.xml`. 번역 키 `FrontierRaids_FloraDevourers*`.

## 확인한 게임 동작

- `Building_Door.PawnCanOpen`은 세력보다 먼저 `Pawn.CanOpenAnyDoor` → `LordJob.CanOpenAnyDoor(pawn)`를 봄. 도중에 값이 바뀌면 `Reachability.ClearCacheFor(pawn)`이 필요 [추측].
- `JobGiver_ReactToCloseMeleeThreat`는 로드 임무보다 먼저 실행되고 `mindState.meleeThreat`가 null이면 반격하지 않음.
- `Faction.Notify_MemberTookDamage`는 호감도를 깎는 방식이라 숨은 세력은 저절로 적대가 되지 않을 수 있음 [추측] → `SetRelationDirect`로 바꿈.
- `TribeBase`에는 `xenotypeSet`이 없어 그대로 두면 일반인만 나옴.
- 상태의 기술 증감(`HediffDef.aptitudes`)은 Anomaly가 켜져 있을 때만 더해짐(그래서 버프에서 뺀 기술 증감을 다시 넣으려면 주의).
