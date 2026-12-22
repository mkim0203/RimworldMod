# 습격 2 코드 위치: 사격 전문가

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidSpecialist.cs` | `IncidentWorker_RaidSpecialist`(2·3 공통 부모) | `TryExecuteWorker`(전용 세력·편성 제한), `GetOrCreateSpecialistFaction`, `EnsureSpecialistRoles`, `RenameForThisRaid`, `ApplyRaidEffect`, `TryAssignRole` |
| 〃 | `IncidentWorker_RaidShootingSpecialist` / `IncidentWorker_RaidMeleeSpecialist` | `GroupFits`, `IsCandidate`, 능력·지연 설정 |
| `RaidPawnTask_UseAbility.cs` | `RaidPawnTask_UseAbility` | `TickTask`(정해진 때 능력 1회 사용), `InCombat` |
| `SpecialistAuraUtility.cs` | `SpecialistAuraUtility` | `Tick`(사수 감독 효과를 주변 아군에게) |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | `TryDraw`(이념 역할 아이콘) |
| `Patches/Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.cs` | (공통 패치) | 편성 제한 |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

세력 Def: `Build/FrontierRaids/1.7/Defs/FactionDefs/FrontierRaids_Factions.xml` (`FrontierRaids_SpecialistBand`). 3번과 같은 파일을 씁니다.

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 2 | 사격 전문가 + 사수 감독 | 구현 대상 (스킬 사용은 어려우면 보류) | Ideology | 5%, 최대 10명. 등장 5초 후 사수 감독 사용. 염색 |

### 클래스 메모
- **`IncidentWorker_RaidSpecialist`** (추상, `Raids/`): 5% 선정, 이념에 역할이 있으면 `Precept_Role.Assign`, 없으면 능력만, 선호색 염색(습격 2, 3). 염색·인원 계산은 `FrontierRaidUtility.DyeApparelFavoriteColor` / `CountByFraction`.
- **`RaidPawnTask_UseAbility`**: 등장 후 지연 또는 전투 시작 시 `Ability.Activate(자신)`(습격 2, 3). **`RaidPawnTask_DeadlifeDust`**: 3초마다 시체 3구 확인 후 모조먼지 방출(습격 4).

### 필요한 RimWorld 클래스·Def (작성 당시 [추측], 1.7에서 확인 필요)
**습격 2·3**: `Precept_Role` (`IdeoRole_ShootingSpecialist`, `IdeoRole_MeleeSpecialist`), `Precept_Role.Assign`, `pawn.Ideo`, `AbilityDef "MarksmanCommand"`(사수 감독), `AbilityDef "BerserkTrance"`(광폭화), `pawn.abilities`, `Ability.QueueCastingJob` / `Ability.Activate`.

## 추가 (2026-12-21)

- `IncidentWorker_RaidSpecialist.FindRandomHostileFaction`, `HasEnoughPoints`, `UseRandomHostileFaction`: 기존 적대 세력 랜덤 선택(없으면 `GetOrCreateSpecialistFaction`).
- `SpecialistIconDrawer.TryDrawSpecialist`: 적대 폰의 전문가 역할/능력 아이콘.
- (2026-12-22) `IncidentWorker_RaidSpecialist.FixRoleSkill`: 뽑힌 폰 전원의 역할 기술을 조건 레벨(6)로 고정(`ApplyRaidEffect`에서 호출). 게임 쪽은 `Ideo.IdeoTick` → `Precept_Role.Tick` → `Precept_RoleMulti.RecacheActivity` → `ValidatePawn`/`RequirementsMet`에서 조건 미달이면 `Unassign`.
- (2026-12-22) `TryAssignRole`: 이념에 역할이 없으면 `GetOrCreateSpecialistFaction`의 이념으로 `Pawn_IdeoTracker.SetIdeo`. 원래 이념은 `GameComponent_RaidEffects.RecordIdeo`(`RaidEffectKind.Ideo`, `RaidEffectTracker.cs`)에 id로 기록.
- (2026-12-22) `MeetsRequirementsExceptIdeo`: 이념을 바꾸기 전 역할 조건 검사(`RoleRequirement_SameIdeo` 제외).
- (2026-12-22) 전문가용 이념 이름: `EnsureSpecialistRoles`에서 설정, 번역 키 `FrontierRaids_SpecialistIdeoName`(`Languages/*/Keyed/FrontierRaids.xml`).
