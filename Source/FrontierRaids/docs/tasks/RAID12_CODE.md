# 습격 12 코드 위치: 부자연적 재생

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidUnnaturalRegeneration.cs` | `IncidentWorker_RaidUnnaturalRegeneration` | `TryExecuteWorker`(세력 랜덤), `ApplyRaidEffect`(`RapidRegeneration` 부착, 한계량 `RegenCurve`) |
| `Patches/Patch_Pawn_HealthTracker_AddHediff.cs` | 공통 패치 | 쓰러질 때 매 틱 나는 오류 방지 |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | `TryDrawRegeneration`(`UI/Abilities/UnnaturalHealing`) |

- Def: `FrontierRaid_UnnaturalRegeneration`.

## 확인한 게임 동작

- 한계량은 원래 `UnnaturalCorpseTracker.TurnAwoken`이 `CombatPointsPerHpRegenCurve`(비공개)로 `SetHpCapacity`를 정하는 것과 같은 계산.
- 적 인간형이 '쓰러지면 사망'에 걸리면 `CheckForStateChange`가 죽지 않는 폰의 뇌에 `MissingBodyPart`를 반복해 붙여, 부위가 null인 상태와 `HealthTickInterval` 오류가 생김 → 위 패치로 막음.
