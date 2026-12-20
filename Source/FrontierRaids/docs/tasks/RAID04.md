# Frontier Raids — 습격 4

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


크립조이너 모조먼지 방출(Shambler dust/raise)  을 사용한 습격

이벤트 발생시 폰 등장비율은 5% 확률로 등장합니다. 최대 10명 등장합니다.

모조 먼지 방출은 크립조이너 폰 근처에 시체가 3구 이상있으면 사용가능할때 사용합니다. 시체 3구 이상 체크 주기는 3초단위로 진행합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_DeadlifeDust`(Anomaly 필요) + `IncidentWorker_RaidDeadlifeDust`. 인간형 세력만. 습격 폰 5%(최소 1, 최대 10)에게 크립조이너 '망자의 군주'(`ShamblerOverlord`) 능력 `ReleaseDeadlifeDust`를 부여. `RaidPawnTask_DeadlifeDust`가 180틱마다 반경 4.9칸 안의 말라붙지 않은 시체를 세어 3구 이상이고 `CanCast`면 `Ability.Activate(자신)`. 재사용 대기(1일) 후 다시 사용. 맵을 떠나면 끝.
- 확인: `CompAbilityEffect_ReleaseGas`는 시전자 세력으로 `GasUtility.AddDeadifeGas`를 부름 → 망자는 습격자 편(IL 확인).
- 결정 (2026-12-20 사용자): 크립조이너를 포함한 습격, 바꿔치기 방식(인원·규모 그대로). → 워커 실행 중 `GeneratePawns` Postfix가 인간형 습격자 5%(최소 1, 최대 10)를 `CreepJoinerFormKindDef`(CanOccurRandomly, Weight 가중) 폰으로 `PawnGenerator.GeneratePawn(form, 습격 세력)` 생성해 교체, 원래 폰은 `PassToWorld(Discard)`. 능력은 크립조이너 폰에게만 줌(교체 실패 시 일반 습격자 5%에게 대신).
- 결정 [해석]: 크립조이너는 외형·배경만 쓰고 합류 이벤트용 장단점(배신, 이탈 등)은 동작하지 않게 함(아래 오류 수정 참고). "근처"는 반경 4.9칸.
- 오류 수정 (2026-12-20 게임 테스트): `PawnGenerator`로만 만든 크립조이너는 트래커의 `downside` 등이 비어 있어 `Pawn_CreepJoinerTracker.CheckTriggersTickInterval`에서 매 틱 NullReferenceException. → `CreepjoinerRaiderUtility.Prepare`가 장단점 Def를 채우고(장점은 `ShamblerOverlord`) 비공개 `duplicated`=true로 트래커를 비활성화(배신·이탈 효과 없음, 외형 유지). 기존 저장: `MapComponent_FrontierRaids.FinalizeInit`가 맵·월드의 플레이어 외 크립조이너 중 장단점이 빈 폰을 같은 방식으로 고침.
- 추가 (2026-12-20 사용자): 모조생명 먼지 방출 능력을 가진 적대 폰(크립조이너 습격자) 몸 중앙에 그 능력 아이콘(`AbilityDef.uiIcon`, 흰색) 표시. `SpecialistIconDrawer`(습격 2·3 아이콘과 같은 방식).
- 오류 수정 (2026-12-20 게임 테스트): 습격 4가 가끔 발생하지 않음. `PawnGenerator.GeneratePawn`은 생성에 계속 실패하면 null을 돌려주거나 예외를 다시 던짐(IL 확인) → 크립조이너 생성 실패 시 null이 습격 목록에 들어가 습격 전체가 실패할 수 있었음. → `SwapCreepjoiners`가 예외·null이면 원래 습격자를 그대로 둠. 함께 보고된 "Could not get new name (CC_NamerPerson_Chapchu)" 로그는 다른 모드(Chapchu 습격 동행 + Kimchianz 이름 규칙)의 오류 로그이며 습격을 멈추지 않음(Chapchu 소스 확인). Chapchu는 적대 인간형 습격마다 1~2명을 자기 종족으로 바꾸므로 크립조이너가 바뀔 수도 있음(그때는 능력이 일반 습격자에게 감).
- 남은 일: 게임 안 테스트.
- 구조 변경 (2026-12-20, 습격 13 구현): 바꿔치기를 공용으로 바꿈. `Patch_PawnGroupMakerUtility_GeneratePawns.SetSwap(비율, 최대, 생성 함수)`에 크립조이너 생성 함수(`MakeCreepjoiner`)를 넘김. 동작은 같음.
