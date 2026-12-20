# Frontier Raids — 습격 1

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


특제 무기 습격. 

이벤트 발생시 특제 무기를 착용한 폰 등장비율은 5% 확률로 등장합니다.

~~단 특제 무기는 95% 확률로 생체인증 상태로 해당 폰만 착용가능
5% 확률로 일반 특재 무기로 등장~~

특제 무기 들고 있는 적재 폰은 사망시 아이템이 파괴 되도록 산성 화기 인공 신체 부품(Death acidifier) 이 장착된 상태로 등장하세요.
    이유 : '특제 무기'의 대상 `ThingDef` 목록과 일반/생체인증 무기 구분 기준이 지정되지 않았습니다.


특제 무기 들고 있는 적대 폰은 의류 색상을 폰 본인이 좋아하는 색상으로 염색하여 등장합니다.

처리 흐름은 다음과 같습니다.
1. 습격 폰의 주 장비 확인
2. 근접 무기는 제외하고 원거리 무기만 판별
3. 대상 폰 5%를 선정
4. 기존 원거리 무기를 제거·파괴
5. 특제 무기 대상 폰을 5% 선정한 뒤, 기존 원거리 무기 기준으로 옵션이 랜덤인 특재 무기 장착합니다. 단 바닐라 원거리 무기 전체에서 소모성·유틸리티·일회성 로켓 발사기를 제외
6. Death acidifier 이식 및 의류 선호색 염색

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_UniqueWeapon` IncidentDef(Odyssey 필요) + `IncidentWorker_RaidUniqueWeapon`. 인간형 세력만. 원거리 무기를 든 폰(일회성 로켓 발사기 `*OneUse*` verb, 수류탄 `Grenades` 분류 제외) 중 선정 → 기존 무기 `DestroyEquipment` → 같은 무기의 `{defName}_Unique`가 있으면 그것, 없으면 세력 기술 수준에 맞는 특제 무기 중 랜덤(특성은 `CompUniqueWeapon.PostPostMake`가 랜덤 부여) → `DeathAcidifier` 헤디프를 몸통(corePart)에 추가 → 입은 옷을 `story.favoriteColor`로 `CompColorable.SetColor`.
- 확인: Death acidifier는 1.7에서 Core 정의(`Hediffs_BodyParts_Bionic.xml`)라 Royalty 불필요. 특제 원거리 무기는 Odyssey에 13종뿐(`Weapons_Unique.xml`).
- 결정 (2026-12-20 사용자): 특제 무기는 습격 종류(부족민, 해적 등)에 맞게. → 자기 무기의 특제 버전이 우선. 없으면 세력 `techLevel`이 중세 이하(부족민)면 중세 이하 특제 무기(장궁), 산업 이상(해적 등)이면 산업~세력 기술 수준 특제 총기 중 랜덤 [해석]. 맞는 게 없으면 기술 수준 이하 전체 → 전체 순으로 대체.
- 결정 [해석]: 선정 인원 = 습격 폰 수의 5%를 반올림, 최소 1명·최대 10명(사용자가 바꾸라고 하지 않음). 생체인증은 취소선이라 안 씀.
- 추가 (2026-12-20 사용자): 옷과 함께 머리카락도 선호색으로 염색(`FrontierRaidUtility.DyeApparelFavoriteColor`에서 `story.HairColor` 설정).
- 남은 일: 게임 안 테스트(염색 반영, 사망 시 장비 용해).
- 편성 제한 (2026-12-20 사용자 요청): 특제 무기는 원거리만이라 근접 전용 편성이 뽑히면 대상이 없음. 습격 2와 같은 `Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker`로 원거리 무기를 드는 폰 종류가 있는 편성만 남기고 commonality 가중치로 다시 고름. 맞는 편성이 없으면 원래 편성 유지.
