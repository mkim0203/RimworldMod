# Frontier Raids — 습격 3

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


근접 전문가+광폭화

이벤트 발생시 폰 등장비율은 5% 확률로 등장합니다. 최대 10명 등장합니다.

근접 전문가인 폰은 전투 시작시 광폭화를 사용합니다.

근접 전문가인 적대 폰은 의류 색상을 폰 본인이 좋아하는 색상으로 염색하여 등장합니다.

광속화 스킬을 적대 폰이 사용하기 어려우면 스킬 사용은 보류 합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_MeleeSpecialist`(Ideology 필요) + `IncidentWorker_RaidMeleeSpecialist`(부모 `IncidentWorker_RaidSpecialist`, 습격 2와 공유). 근접 무기를 들었거나 맨손인 폰 중 5%(최소 1, 최대 10) 선정 → 이념에 `IdeoRole_MeleeSpecialist`가 있으면 역할 부여, 없으면 `BerserkTrance` 능력만 → 선호색 염색 → `RaidPawnTask_UseAbility`(waitUntilCombat)가 전투 시작 시 `Ability.Activate(자신)`.
- 결정 [해석]: "전투 시작" = 최근 2초 안에 공격당함/공격함, 또는 노리는 적(`mindState.enemyTarget`)이 12칸 안. 하루 동안 전투가 없으면 포기. 원거리 무기 폰은 근접 전문가 역할(원거리 무기 금지)과 맞지 않아 후보에서 뺌.
- 결정 (2026-12-20 사용자): 습격 2와 같은 숨은 전용 세력(전문가 습격대, 전용 이념에 근접 전문가 역할 포함)으로 습격. 자세한 내용은 RAID02 작업 내역.
- 추가 (2026-12-20 사용자): 전문가 몸 중앙에 이념 역할 아이콘 표시(기본 게임과 같은 아이콘·이념 색, `SpecialistIconDrawer`, `MapComponent_FrontierRaids.MapComponentUpdate`). 고유 능력은 한 번만 사용(현재 방식 유지).
- 추가 (2026-12-20 사용자): 옷과 함께 머리카락도 선호색으로 염색(`FrontierRaidUtility.DyeApparelFavoriteColor`에서 `story.HairColor` 설정).
- 남은 일: 게임 안 테스트. 근접 무기 폰이 적은 세력(예: 해적)은 실제 인원이 5%보다 적을 수 있음.
- 편성 제한 (2026-12-20 사용자 요청): 원거리 전용 편성이 뽑히면 근접 전문가가 나올 수 없어 제외. 이 습격 동안 근접 무기나 맨손인 폰 종류가 있는 편성만 남기고 commonality 가중치로 다시 고름(습격 2와 같은 패치). 맞는 편성이 없으면 원래 편성 유지.
