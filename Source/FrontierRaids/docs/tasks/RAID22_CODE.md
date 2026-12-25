# 습격 22 코드 위치: 복제술사

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드(부모 클래스, 설정)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidDuplicator.cs` | `IncidentWorker_RaidDuplicator` | 세력(호락스)·전략·진입 고정. `StartRitualLord`: 술사 선정, 기본 돌격 무리를 의식 무리로 교체, 무기 2점 지급, 작업 등록. `RitualCells`: 술사별 의식 자리 |
| 같은 파일 | `DuplicationUtility` | `BestColonist`(복제 대상), `MakeWeaponFor`(기술에 맞는 무기, `IsExcluded`로 고유 무기·저격총 제외), `MakeWoodenMace`(대체 무기) |
| 같은 파일 | `LordJob_DuplicatorRitual`, `LordToil_DuplicatorRitual` | 의식 → 돌격 상태. 술사는 `Goto`/`Invoke`, 나머지는 `FrontierRaids_GuardDuplicators` 임무(`1.7/Defs/DutyDefs/FrontierRaids_DuplicatorAI.xml`) |
| 같은 파일 | `Trigger_DuplicatorHit` | 술사 피격·상실·체포 시도 시 돌격 |
| `RaidPawnTask_DuplicationRitual.cs` | `RaidPawnTask_DuplicationRitual` | 술사 한 명의 진행(저장됨): `TickTravel` → `TickEffects`/`CompleteRitual`(3시간) → `CloneArmed` × 2 → 모두 끝나면 `DoneMemo`. 시간 상수도 여기 |

- `JobGiver_GuardDuplicators`(워커 파일): 호위가 폰만 노리게 함(`ExtraTargetValidator`).
- `LordToil_DuplicatorRitual.EndOldJobs`: 기본 돌격 무리가 도착 순간 준 작업(포탑 공격 등)을 끝냄. 무리만 바꾸면 폰의 현재 작업은 남으므로 필요.
- 붉은색 교차: `RaidPawnTask_DuplicationRitual.RedAmount`(주기 `ColorCycleTicks`), `DrawGlow`(`MapComponentUpdate`에서 호출) → `RitualGlowDrawer`. 모트는 `Mote.instanceColor`로 색을 입힘.
- 술사 표시: `MapComponent_FrontierRaids.MarkDuplicator`/`IsMarkedDuplicator`(ID 저장), `SpecialistIconDrawer.TryDraw`(`DuplicatorIconPath`), 염색은 `FrontierRaidUtility.DyeApparelFavoriteColor`.
- XML: `FrontierRaid_Duplicator`(raidNumber 22, Anomaly). 번역 키 `FrontierRaids_LetterExtra_FrontierRaid_Duplicator`, `FrontierRaids_Duplicator*`(영문·한글), 한글 DefInjected.

## 확인한 게임 코드 (2026-12-24, IL)

- 복제: `AnomalyUtility.TryDuplicatePawn(원본, 칸, 맵, out 복제체, 세력, 크립조이너 허용, 무작위 결과, 나쁜 결과)`. 복제·세력 변경·소환까지 함. 뒤의 두 값을 false로 주어 복제 부작용(병)을 막음. 장비는 복사하지 않음.
- 광신도 의식 연출: `PsychicRitualToil_InvokeHorax`의 `TickVfx`, `TickSound`, `UpdateProgressBar`. 의식 하나에 로드 하나가 필요한 구조라 술사별 동시 의식에는 못 쓰고, 같은 효과·소리를 직접 재생. 촛불 원만 자리가 겹치지 않게 반지름 2.5칸으로 정함.
- `DutyDefOf.Invoke`(`JobGiver_StandAndStare`)는 폰이 `focusSecond` 칸에 정확히 있어야 작동하므로 도착 전에는 `Goto`.
- (2026-12-25) `IncidentWorker_RaidDuplicator.InVacuum`: 진공 맵이면 `CanFireNowSub`·`TryExecuteWorker` 거부, `ManualFailReason`으로 이유 표시.
