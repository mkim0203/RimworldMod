# 습격 27 코드 위치: 기분좋은 림들

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

모두 `Raids/IncidentWorker_RaidHappyRims.cs`

| 클래스 | 주요 메서드 / 역할 |
|---|---|
| `IncidentWorker_RaidHappyRims` | 전략·진입 고정. `ApplyRaidEffect`(`GiveWeapon`, `GiveBeer`, 버프), `StartDrinkingLord`(기본 돌격 무리를 술자리 무리로 교체) |
| `LordJob_HappyRims`, `LordToil_HappyRimsDrink` | 마시기·대기 → 돌격. `NextDrink`, `CheckProgress`(시간 계산, `ReadyMemo`), 시간 상수 |
| `Hediff_BeerCourage` | 술기운. `ShouldRemove`·`TickInterval`(제거 조건), `Notify_PawnDied`(부활 대비), `RemoveFrom`(맵을 떠날 때 `Patch_WorldPawns_AddPawn`이 호출) |
| `JobGiver_DrinkRaidBeer`, `Trigger_HappyRimsAttacked` | 소지품 맥주를 한 병씩 `Ingest` / 다른 편에게 공격받으면 돌격 |

- Def: `FrontierRaid_HappyRims`, `1.7/Defs/DutyDefs/FrontierRaids_HappyRimsAI.xml`, `1.7/Defs/HediffDefs/FrontierRaids_HappyRims.xml`(버프 수치). 번역 키 `FrontierRaids_HappyRims*`.
- 습격 22의 `LordToil_DuplicatorRitual.EndOldJobs`, `JobGiver_GuardDuplicators`를 같이 씀. 고칠 때 함께 확인.

## 확인한 게임 동작

- `Beer`, `WoodLog`: 둘 다 주무기로 장착 가능(`equipmentType` Primary + `CompEquippable`).
- `Toils_Ingest.FinalizeIngest`는 배고프면 여러 개를 먹으므로 `job.count = 1`, `ingestTotalCount = true`.
- `JobGiver_PickUpOpportunisticWeapon`: 맥주병·통나무는 점수 0이라 다른 무기를 주움 → `LordToil_AssaultColony`의 `canPickUpOpportunisticWeapons`로 끔.
- `Trigger_PawnHarmed.SignalIsHarm`은 공격자를 가리지 않으므로 따로 거름.
- `Pawn_HealthTracker.HealthTick`: `ShouldRemove`를 매 틱 확인해 지움. `Hangover`는 취기(`AlcoholHigh`)가 사라져야 보임.
- 버프 수치의 출처(Biotech GeneDef): `Robust`, `MeleeDamage_Strong`, `MoveSpeed_Slow`. 세 스탯은 모두 Core에 있음.
