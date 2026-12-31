# 습격 26 코드 위치: 트럼보 부족

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidThrumboTribe.cs` | `IncidentWorker_RaidThrumboTribe` | `TryExecuteWorker`, `MakePeople`, `GivePemmican`, `MakeThrumbos`(수·알파 확률), `FindCamp`(`DistanceFromColony`, `HasCampSpace`), `CanLightFireAt`, `GetOrCreateFaction` |
| 〃 | `LordJob_ThrumboTribe` | `CreateGraph`(야영 → 떠남 / 적대 시 공격 → 떠남), `LordJobTick`(모닥불 연료, 사냥 세력, 포효 `TryRoar`·`CanScare`), `LightCampfire`, `Notify_Attacked`(빗나간 총알 제외) |
| 〃 | `LordToil_ThrumboCamp`, `LordToil_ThrumboAssault`, `LordToil_ThrumboLeave` | 단계별 임무 |
| 〃 | `JobGiver_ThrumboCampfire`, `JobDriver_LightThrumboCampfire`, `JobGiver_EatCarriedPemmican` | 모닥불, 페미컨 먹기 |
| `ThrumboHunters.cs` | `ThrumboHunters`, `LordJob_ThrumboHunters`, `LordToil_ThrumboHunt`, `JobGiver_ThrumboHunterFight`, `JobGiver_ThrumboHunterAdvance` | 사냥 세력 도착(`TryArrive`)과 행동. AnimaPilgrims의 `PilgrimHunters.cs`와 같은 방식 |

- Def: `FrontierRaid_ThrumboTribe`, 세력 `FrontierRaids_ThrumboTribe`, `1.7/Defs/DutyDefs/FrontierRaids_ThrumboTribeAI.xml`. 번역 키 `FrontierRaids_ThrumboTribe*`, `FrontierRaids_ThrumboHunters*`.

## 확인한 게임 동작

- `Pawn_MindState.Notify_DamageTaken`: 식인 상태 전환은 세력이 없는 동물만.
- `FleeUtility.ShouldAnimalFleeDanger`: 무리에 속한 동물은 도망가지 않음. `Animal.xml`에 `LordDuty`가 있어 무리 임무를 따름.
- `FactionIdeosTracker.ChooseOrGenerateIdeo`: 숨은 세력은 `CanUseIdeo`를 통과한 기존 이념을 재사용하고 없으면 새로 만듦.
- 포효: `ThrumboRoar`(트럼보), `TerrorRoar`(알파). 게임 AI는 `aiCanUse`인 능력만 쓰는데 `ThrumboRoar`에는 없음. `CompAbilityEffect_RequiresTrainable`(훈련 필요)은 `AICanTargetNow`와 버튼만 막고 `Ability.CanCast`는 막지 않음 → 직접 부름.
