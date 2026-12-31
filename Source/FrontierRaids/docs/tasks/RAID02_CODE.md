# 습격 2·3 코드 위치: 사격 전문가, 근접 전문가

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidSpecialist.cs` | `IncidentWorker_RaidSpecialist`(2·3 부모) | `TryExecuteWorker`(세력·편성 제한), `FindRandomHostileFaction`/`UseRandomHostileFaction`, `GetOrCreateSpecialistFaction`, `EnsureSpecialistRoles`(전문가용 이념과 이름, 키 `FrontierRaids_SpecialistIdeoName`), `RenameForThisRaid`, `ApplyRaidEffect`, `FixRoleSkill`(기술 6), `TryAssignRole`(역할·이념 변경), `MeetsRequirementsExceptIdeo` |
| 〃 | `IncidentWorker_RaidShootingSpecialist`, `IncidentWorker_RaidMeleeSpecialist` | `GroupFits`, `IsCandidate`, 능력(`MarksmanCommand`, `BerserkTrance`)과 지연 |
| `RaidPawnTask_UseAbility.cs` | `RaidPawnTask_UseAbility` | `TickTask`(능력 1회 사용), `InCombat`(전투 시작 판정) |
| `SpecialistAuraUtility.cs` | `SpecialistAuraUtility` | `Tick`: `MarksmanCommandBuff`를 주변 아군에게(30틱마다) |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | `TryDrawSpecialist` |

- Def: `FrontierRaid_ShootingSpecialist`, `FrontierRaid_MeleeSpecialist`, 세력 `FrontierRaids_SpecialistBand`.
- 원래 이념은 `GameComponent_RaidEffects.RecordIdeo`가 기록.

## 확인한 게임 동작

- `Ideo.IdeoTick` → `Precept_Role.Tick` → `Precept_RoleMulti.RecacheActivity` → `ValidatePawn`/`RequirementsMet`: 조건에 못 미치면 역할을 `Unassign`.
- 역할 조건에 "이미 같은 이념"(`RoleRequirement_SameIdeo`)이 있어, 이념을 바꾸기 전 검사에서는 이것만 뺌.
- `MarksmanCommand`의 `HediffComp_GiveHediffsInRange`는 `onlyTargetColonists=true`.
