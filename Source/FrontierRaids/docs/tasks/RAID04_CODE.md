# 습격 4 코드 위치: 모조먼지

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidDeadlifeDust.cs` | `IncidentWorker_RaidDeadlifeDust` | `TryExecuteWorker`(바꿔치기 `SetSwap`), `MakeCreepjoiner`, `ApplyRaidEffect`(능력 `ReleaseDeadlifeDust`) |
| `RaidPawnTask_DeadlifeDust.cs` | `RaidPawnTask_DeadlifeDust` | `TickTask`(180틱마다 시체 확인 후 사용) |
| `CreepjoinerRaiderUtility.cs` | `CreepjoinerRaiderUtility` | `Prepare`(장단점 Def를 채우고 비공개 `duplicated`=true로 비활성화), `NeedsRepair` |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | 능력 아이콘 |

- Def: `FrontierRaid_DeadlifeDust`.
- 주의: `PawnGenerator`로만 만든 크립조이너는 장단점이 비어 `Pawn_CreepJoinerTracker.CheckTriggersTickInterval`에서 매 틱 오류가 나므로 `Prepare`가 꼭 필요.
