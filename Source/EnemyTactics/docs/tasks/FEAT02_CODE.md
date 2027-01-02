# FEAT02 코드 위치

> 경로는 `Source/EnemyTactics/` 기준. 임무 Def는 `Build/EnemyTactics/1.7/Defs/EnemyTactics_BattleTest.xml`.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `BattleTest.cs` | `BattleTest` | 메뉴 `ComparisonBattle`(인원 `Sizes`), 진행 `StartRound`/`Tick`/`EndRound`/`CleanUp`/`Finish`, 입구 `TryFindEntries`, 장비 맞추기 `Equalize`, 직접 조종 시험 `PlayerBattle`/`StartPlayerRound`/`MakeSpecialistRole`/`GenerateColonist`/`FinishPlayer`(역할을 못 줄 때의 효과 Def `EnemyTactics_TestShootingSpecialist`), 중단 `StopBattle`, 참가자 확인 `IsTestPawn`/`Applies`(`CombatPlanner.IsEnemyFighter`에서 씀), 적대 판정 `OverridesHostility`, 표시 `DrawSideLabel` |
| `BattleTest.cs` | `LordJob_BattleTest`, `LordToil_BattleTest` | 도망·납치·건물 파괴 없는 전투 임무 |
| `BattleLog.cs` | `BattleLog` | 움직임 기록 `Start`/`Sample`. `decision` 열은 `Fighter.decision`(`SquadMoveJob`에서 정함), `hittable`은 가까운 5명 중 지금 쏠 수 있는 수 |

## 패치 대상과 이유 (참가자가 없으면 바로 끝남)

| 대상 | 이유 |
|---|---|
| `Thing.TakeDamage` | 적에게 준 피해와 아군 오사 피해를 셈(`AddDamage`) |
| `FactionIdeosTracker.RecalculateIdeosBasedOnPlayerPawns` | 직접 조종 시험 중 시험용 이념이 정착지의 주 이념이 되지 않게 건너뜀 |
| `TickManager.DoSingleTick` | 60틱마다 승패 확인. GameComponent로 만들면 저장 파일에 흔적이 남음 |
| `GenHostility.HostileTo(Thing, Thing)`, `(Thing, Faction)` | 참가자가 상대편만 적으로 보게 함 |
| `AttackTargetsCache.GetPotentialTargetsFor` | 세력 단위 적 목록에서 정착민·포탑을 뺌. `JobGiver_AIGotoNearestHostile`은 이 목록을 적대 확인 없이 씀 |
- `ThinkNode_ConditionalNPCCanSelfTendNow`: 플레이어와 적대인 세력은 자가 치료 안 함. `LordToil.AllowSelfTend`가 false면 누구도 안 함.
