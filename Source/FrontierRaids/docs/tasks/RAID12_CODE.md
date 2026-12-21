# 습격 12 코드 위치: 부자연적 재생

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidUnnaturalRegeneration.cs` | `IncidentWorker_RaidUnnaturalRegeneration` | `ApplyRaidEffect`(급속 재생 부착, 재생량 곡선 `RegenCurve`) |
| `Patches/Patch_Pawn_HealthTracker_AddHediff.cs` | (공통 패치) | 쓰러질 때 매 틱 오류 방지 |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 12 | 부자연적 재생 | 완료 (2026-12-20) | Anomaly (`RapidRegeneration` 헤디프 [해석]) | 5%, 최대 10명. 급속 재생, 한계량은 원래 게임 규칙(습격 포인트), 재생량이 남으면 죽지 않음. 선호색 염색 |

## 추가 (2026-12-21)

- `SpecialistIconDrawer.cs` `TryDrawRegeneration`: 급속 재생 적대 폰에 `UI/Abilities/UnnaturalHealing` 아이콘(하늘색 `RegenerationIconColor`).
- `IncidentWorker_RaidUnnaturalRegeneration.TryExecuteWorker`: 세력이 없으면 `FrontierRaidUtility.RandomHostileHumanlikeFaction`으로 적대 세력 랜덤 선택.
- `Patches/Patch_WorldPawns_AddPawn.cs`: 비공개 `WorldPawns.AddPawn` prefix. 살아 있고 변이체가 아닌 폰이 월드로 갈 때 `RapidRegeneration` 제거(`RemoveRegeneration`). `MapComponent_FrontierRaids.FinalizeInit`에서 기존 월드 폰도 정리(2026-12-21).
