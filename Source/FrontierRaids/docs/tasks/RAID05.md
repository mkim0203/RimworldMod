# Frontier Raids — 습격 5

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


포탑 배낭(Turret pack) 을 활용한 습격

포탑 배낭을 착용한 폰이 공격당하면 포탑을 설치합니다.

최대 10명 포탑 팩을 착용하여 등장합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_TurretPack` IncidentDef(Anomaly 필요) + `IncidentWorker_RaidTurretPack`. 인간형 세력만. 도착한 습격자 중 일부에게 `Apparel_PackTurret`을 입힘(벨트 칸이 겹치면 원래 옷은 사라짐). `RaidPawnTask_DeployTurretPack`이 30틱마다 `mindState.lastHarmTick`을 보고, 공격당했으면 2.9~7.9칸 거리의 빈 칸에 `UseVerbOnThing` 작업(플레이어 명령과 같은 방식)으로 포탑을 발사. 실패하면 120틱 뒤 다시 시도. 배낭이 사라지면(1회용) 끝.
- 수정 (2026-12-20 게임 테스트: 피격돼도 포탑을 설치하지 않음): `UseVerbOnThing` 작업 방식을 버리고, 피격 감지(15틱마다) 즉시 배낭 verb의 `defaultProjectile`(`Grenade_TurretPack`, `Projectile_SpawnsThing`)을 2.9~7.9칸 떨어진 시야 안의 빈 칸으로 직접 `Launch`하고 배낭을 없앰. 포탑 세력은 발사자(습격자) 세력(`Projectile_SpawnsThing.Impact`에서 `Launcher.Faction`, IL 확인). 참고: 플레이어 명령 경로(`Verb.OrderForceTarget`)는 `ai_IsWeapon`이면 `AttackStatic`, 아니면 `UseVerbOnThing`을 씀.
- 결정: 2026-12-20 보류 해제 (사용자 결정).
- 결정 (2026-12-20 사용자): 배낭 착용 인원은 습격 폰 수의 5%, 최대 20명. 최소 1명은 [해석].
- 결정 [해석]: 쓰지 않은 배낭은 일반 장비처럼 시체에 남음. 포탑의 소속은 게임 원본 동작을 따름(습격자 편일 것으로 봄, 게임 확인 필요).
- 남은 일: 게임 안 테스트(AI가 발사 작업을 끝까지 하는지, 포탑 소속).
