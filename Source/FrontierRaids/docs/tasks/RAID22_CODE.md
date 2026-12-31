# 습격 22 코드 위치: 복제술사

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidDuplicator.cs` | `IncidentWorker_RaidDuplicator` | 세력·전략·진입 고정. `StartRitualLord`(술사 선정, 기본 돌격 무리를 의식 무리로 교체, 무기 지급, 작업 등록), `RitualCells`, `InVacuum`(진공 맵 거부), `ManualFailReason` |
| 〃 | `DuplicationUtility` | `BestColonist`, `MakeWeaponFor`(`IsExcluded`), `MakeWoodenMace` |
| 〃 | `LordJob_DuplicatorRitual`, `LordToil_DuplicatorRitual` | 의식 → 돌격. 술사는 `Goto`/`Invoke`, 나머지는 `FrontierRaids_GuardDuplicators` 임무. `EndOldJobs`(습격 27도 씀) |
| 〃 | `JobGiver_GuardDuplicators`(습격 27도 씀), `Trigger_DuplicatorHit` | 호위가 폰만 노리게 함 / 돌격 조건 |
| `RaidPawnTask_DuplicationRitual.cs` | `RaidPawnTask_DuplicationRitual` | 술사 한 명의 진행(저장): `TickTravel` → `TickEffects`/`CompleteRitual` → `CloneArmed` × 2 → `DoneMemo`. 시간 상수. 붉은색 `RedAmount`(`ColorCycleTicks`), `DrawGlow` → `RitualGlowDrawer`(습격 23도 씀) |

- Def: `FrontierRaid_Duplicator`, 임무 `1.7/Defs/DutyDefs/FrontierRaids_DuplicatorAI.xml`. 번역 키 `FrontierRaids_Duplicator*`.
- 술사 표시: `MarkDuplicator`/`IsMarkedDuplicator`, `DuplicatorIconPath`.

## 주의

- 무리만 바꾸면 폰의 현재 작업(도착 순간 받은 포탑 공격 등)은 남음 → `EndOldJobs`로 끝내야 함.
- 게임 임무 `DefendInvoker`는 65칸 안의 적을 쫓아 건물에 끌려가므로 쓰지 않음.

## 확인한 게임 동작

- `AnomalyUtility.TryDuplicatePawn(...)`: 복제·세력 변경·소환까지 함. 마지막 두 값(무작위 결과, 나쁜 결과)을 false로 주어 부작용을 막음. 장비는 복사하지 않음.
- 광신도 의식(`PsychicRitualToil_InvokeHorax`)은 의식 하나에 로드 하나가 필요해 동시 의식에 쓸 수 없음 → 같은 효과·소리를 직접 재생.
- `DutyDefOf.Invoke`는 폰이 `focusSecond` 칸에 정확히 있어야 작동 → 도착 전에는 `Goto`.
