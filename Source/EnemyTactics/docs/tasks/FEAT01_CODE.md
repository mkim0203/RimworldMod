# FEAT01 코드 위치

> 경로는 `Source/EnemyTactics/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `CombatPlanner.cs` | `CombatPlanner` (맵마다 하나, 저장 안 함) | 진입점 `TargetFor`/`ShootTargetFor`/`FallbackTarget`/`AdjustShootingCell`(쏠 자리)/`SpreadOut`/`TrySideStep`/`IsCrowded`/`AllyInLane`(벌려 서기, 사선 확인)/`IsIgnored`, 대상 조건 `IsVanillaGiver`/`IsEnemyFighter`/`TryClassify`(무기 종류, 폭발형 제외), 간격 계산 `PlanIfDue`, 원거리 `PlanSquads`/`FormSquads`/`ChooseSquadTarget`, 함께 이동 `SquadMoveJob`(진입점)/`StartMuster`/`UpdateMuster`/`MusterJob`/`FollowJob`, 전열 `PlanLines`(조별 자리 `lineCell`)/`LineJob`, 걸음 /`PaceOf`/`SetPace`/`RethinkSoon`, 이동 중 멈춰 쏘기 `StopToShoot`, 헛되이 서 있지 않기 `StopWaiting`, 표시용 `FighterOf`/`SquadOf`, 근거리 `PlanMelee`/`FindBetterTarget`/`ChooseMeleeTarget`/`CheckDragged`(끌려다님 확인)/`SetMeleePace`(원거리와 함께 도착), 받아치기 `PlanHold`/`GuardJob`, 카이팅 `PlanKiting`/`TryFindKiteCell`, 감싸기 `PlanEncircle`/`EncircleWith`/`IsChasing`. 수치는 맨 위 상수 |
| `CombatPlanner.cs` | `Fighter`, `FireSquad`, `WeaponClass` | 폰별 기록, 원거리 조, 무기 종류 |
| `Patches.cs` | 패치 9개, `SquadDisplay` | 아래 표. `SquadDisplay.Visible`은 안개·투명 확인 |
| `EnemyTacticsMod.cs` | `EnemyTacticsStartup`, `EnemyTacticsSettings`, `EnemyTacticsMod` | Harmony 시작, 설정 |

## 패치 대상과 이유

| 대상 | 이유 |
|---|---|
| `JobGiver_AIFightEnemy.FindAttackTarget` | 적이 공격 대상을 정하는 곳. 정해 둔 대상이 있으면 원래 검색을 건너뜀 |
| `JobGiver_AIFightEnemy.MeleeAttackJob` | 근접 공격의 재판단 간격(원래 360~480틱)을 줄임 |
| `JobGiver_AIFightEnemies.TryFindShootingPosition` | 엄폐물이 없으면 조원 곁으로, 멀리 가려 하면 지금 자리로 바꿈 |
| `AttackTargetFinder.BestShootTargetFromCurrentPosition` | 서서 쏠 때의 실제 사격 대상 |
| `JobGiver_AIFightEnemy.TryGiveJob` | 쏠 수 있는 적이 없는 조원을 먼저 모으고 조장을 따라가게 함 |
| `Pawn_JobTracker.ShouldStartJobFromThinkTree` | 걷는 중 목적지가 크게 바뀌면 새 이동 작업으로 교체(`ShouldRedirect`) |
| `Pawn_PathFollower.CostToMoveIntoCell(Pawn, IntVec3)` | 한 칸 걷는 시간에 배율을 곱해 걸음을 맞춤 |
| `PawnUIOverlay.DrawPawnGUIOverlay` | 조 번호 표시 |
| `Pawn.DrawExtraSelectionOverlays` | 선택한 적의 조원·대상 연결선 |

## 확인한 게임 코드 (IL)

- `JobGiver_AIFightEnemy.TryGiveJob`: `UpdateEnemyTarget` → 엄폐 중이고 쏠 수 있으면 `Wait_Combat`, 아니면 `TryFindShootingPosition` 후 `Goto`. 원거리 재판단 간격은 `ExpiryInterval_ShooterSucceeded`.
- `JobGiver_AIFightEnemy.UpdateEnemyTarget`: `FindAttackTarget`이 null이면 `chaseTarget`(기본 false)이 아닌 한 대상을 버림.
- `JobDriver_Wait.CheckForAutoAttack`: `Wait_Combat` 중에는 `mindState.enemyTarget`을 쓰지 않고 `BestShootTargetFromCurrentPosition`으로 대상을 따로 고름. 옆 칸의 적은 먼저 근접 공격.
- `JobGiver_AIDefendPoint.TryFindShootingPosition`: 임무 지점(`duty.focus`, `duty.radius`) 안에서만 자리를 찾음.
- `VerbUtility.UsesExplosiveProjectiles`: 투사체의 `explosionRadius`가 0보다 크면 true.
- `JobGiver_AIGotoNearestHostile.TryGiveJob`: 가장 가까운 적에게 `Goto`. 재판단 간격이 거리에 따라 늘어나고(`intervalScalingTarget`) 근처에 적이 있을 때만 재판단함(`expireRequiresEnemiesNearby`).
- `Pawn_JobTracker.JobTrackerTickInterval`: 작업은 `startTick + expiryInterval`가 지났고 **동시에** 틱이 `expiryInterval`의 배수일 때만 재판단함. 곧 재판단시키려면 값을 늘리지 말고 작게 바꿔야 함(`RethinkSoon`).
- `Pawn_JobTracker.Notify_DamageTaken`: 공격받으면 180틱에 한 번까지 재판단함.
- `Pawn_JobTracker.ShouldStartJobFromThinkTree`: 같은 ThinkNode에서 나온 같은 종류의 작업은 이어지는 작업으로 보고 교체하지 않음(`JobDriver.IsContinuation`은 기본 true). 그래서 칸을 목적지로 한 `Goto`는 재판단해도 처음 칸까지 감. 게임의 `JobGiver_AIGotoNearestHostile`은 대상이 적 자체라 따라감.
- `VerbUtility.InterceptChanceFactorFromDistance`: 쏜 곳에서 5칸 안의 폰은 빗나간 탄에 맞지 않고, 12칸부터 확률이 전부 적용됨.
