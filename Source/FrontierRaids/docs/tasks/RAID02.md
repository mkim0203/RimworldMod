# Frontier Raids — 습격 2

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


사격 전문가+사수 감독

이벤트 발생시 폰 등장비율은 5% 확률로 등장합니다. 최대 10명 등장합니다.

사격 전문가인 폰은 등장후 5초후에 사수 감독을 사용합니다.

사격 전문가인 적대 폰은 의류 색상을 폰 본인이 좋아하는 색상으로 염색하여 등장합니다.

사수 감독 스킬을 적대 폰이 사용하기 어려우면 스킬 사용은 보류 합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_ShootingSpecialist`(Ideology 필요) + `IncidentWorker_RaidShootingSpecialist`(부모 `IncidentWorker_RaidSpecialist`, 습격 3과 공유). 인간형 세력만. 원거리 무기를 들고 사격 가능한 폰 중 5%(최소 1, 최대 10) 선정 → 폰 이념에 `IdeoRole_ShootingSpecialist`(여러 명 가능한 역할)가 있으면 `Precept_Role.Assign`, 없으면 `MarksmanCommand` 능력만 부여 → 선호색 염색(`FrontierRaidUtility.DyeApparelFavoriteColor`) → `RaidPawnTask_UseAbility`가 맵 등장 300틱 뒤 `Ability.Activate(자신)`.
- 결정 (2026-12-20 사용자): 전문가 역할이 있는 이념을 가진 신규 1회성 세력으로 습격. → 숨은 고정 세력 `FrontierRaids_SpecialistBand`(`PirateBandBase` 상속, 일반 습격에는 안 뽑힘)를 처음 쓸 때 만들고 전용 이념(`IdeoGenerator.GenerateIdeo`)을 주 이념으로 둠. 이념에 사격·근접 전문가 역할이 없으면 `Ideo.AddPrecept`로 추가. 습격마다 `factionNameMaker`로 세력 이름을 새로 지어 1회성처럼 보이게 함 [해석: 세이브 안전을 위해 매번 새 세력을 만들지 않음]. 소수 이념을 받은 선정 폰은 주 이념으로 옮김. 습격 3과 같은 세력을 씀.
- 결정 [해석]: AI 작업 대신 `Activate`를 직접 불러 바로 사용(시전 동작 없음).
- 추가 (2026-12-20 사용자): 전문가 몸 중앙에 이념 역할 아이콘 표시(기본 게임과 같은 아이콘·이념 색, `SpecialistIconDrawer`, `MapComponent_FrontierRaids.MapComponentUpdate`). 고유 능력은 한 번만 사용(현재 방식 유지).
- 오류 수정 (2026-12-20 게임 테스트): 사수 감독이 본인에게만 적용됨. 원인: 원래 게임 `MarksmanCommand` 헤디프의 주변 버프(`HediffComp_GiveHediffsInRange`)가 `onlyTargetColonists=true`라 플레이어 정착민만 대상. → `SpecialistAuraUtility`가 30틱마다 전문가 세력의 사수 감독 시전자 주변(9.9칸) 같은 세력 인간형에게 `MarksmanCommandBuff`를 주고 연결선·지속시간을 갱신(원래 게임과 같은 버프·범위).
- 추가 (2026-12-20 사용자): 옷과 함께 머리카락도 선호색으로 염색(`FrontierRaidUtility.DyeApparelFavoriteColor`에서 `story.HairColor` 설정).
- 2026-12-21 사용자 결정: 숨은 전용 세력 대신 기존 적대 세력 중 하나를 랜덤으로 골라 습격(습격 2, 3 모두). 여러 번 발생시켰을 때 서로 적대인 세력끼리 뽑히면 서로 싸움(같은 세력·우호 세력이면 한편). 후보: 플레이어 적대 인간형, 이 습격에 맞는 전투 편성(2는 원거리, 3은 근접 폰 종류)이 있고 현재 포인트로 최소 편성을 채울 수 있는 세력. 없으면 기존 숨은 전문가 세력으로 대체.
  - [해석] 이념은 뽑힌 세력의 것을 따르고, 그 세력 이념은 건드리지 않음. 이념에 전문가 역할이 있으면 역할을 주고, 없으면 능력만 줌(기존 동작). 아이콘은 역할이 있으면 역할 아이콘(이념 색), 능력만 받았으면 같은 역할 Def 아이콘(흰색).
  - 참고: 적대 폰 중 원래 전문가 역할을 가진 폰(이 모드 습격이 아닌 일반 습격 포함)에도 같은 아이콘이 보임.
- 오류 수정 (2026-12-21 게임 테스트): 기존 적대 세력으로 바꾼 뒤 사수 감독이 다시 본인에게만 적용됨. 원인: `SpecialistAuraUtility.Tick`이 숨은 전문가 세력 폰만 시전자로 봤음. → 플레이어가 아닌 모든 세력의 MarksmanCommand 보유 폰에 적용(플레이어 정착민은 원래 게임이 처리).
- 남은 일: 게임 안 테스트.
- 편성 제한 (2026-12-20 사용자 요청): 근접 전용 편성이 뽑히면 사격 전문가가 나올 수 없어 제외. `Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker`가 이 습격 동안 원거리 무기(폰 종류의 weaponTags로 판정)를 드는 폰 종류가 있는 편성만 남기고, 게임과 같은 commonality 가중치로 다시 고름. 맞는 편성이 없으면 원래 편성 유지.
