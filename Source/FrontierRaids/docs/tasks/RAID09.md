# Frontier Raids — 습격 9

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


1회성 신규 새력 등장 메카+혼합종족+아노말리+곤충 등 혼합 습격

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_MixedFactions` + `IncidentWorker_RaidMixedFactions`, 숨은 세력 `FrontierRaids_MixedHorde`(`Defs/FactionDefs/FrontierRaids_Factions.xml`, hidden, permanentEnemy, 일반 습격에는 안 뽑힘, 처음 쓸 때 `FactionGenerator.NewGeneratedFaction`으로 생성). 참여 후보: 플레이어·곤충·숨은 세력·패배 세력 제외, Combat 편성이 있는 세력 + Anomaly 존재 세력(괴물 편성 중 랜덤, 금속공포 제외). 2~전부 랜덤. 기본 습격 파이프라인(`ImmediateAttack` 고정)을 쓰고, `GeneratePawns` Postfix가 숨은 세력 차례일 때 각 세력 편성으로 포인트 균등 분배해 폰을 만든 뒤 `SetFaction(숨은 세력)`. 세력마다 최소 편성 포인트보다 작으면 최소값으로 올림. 참여 세력 이름을 알림으로 표시.
- 결정 [해석]: 금속공포는 다른 폰 안에 숨는 괴물이라 제외. 망자(Shamblers)는 존재 세력 편성 중 하나로 포함.
- 결정: 2026-12-20 보류 해제 (사용자 결정). 숨은 적대 세력 하나를 두고 재사용하는 방식.
  - 2026-12-20 사용자 결정: 숨은 고정 적대 세력 하나를 재사용. 게임에 있는 세력을 그때그때 읽어와서 다른 종족 모드 세력도 포함.
  - 2026-12-20 사용자 결정: 습격 포인트를 참여 세력 수로 균등 분배. 각 세력 폰은 게임 기본 습격 생성 방식(폰 종류별 기본 포인트)으로 만듦. 인원 수는 같을 필요 없음.
  - 2026-12-20 사용자 결정(변경): 적대 여부와 상관없이 플레이어 세력만 빼고 전투 편성이 있는 세력은 전부 참여. 폰 종류만 빌려 숨은 세력 소속으로 만들므로 원래 세력과의 관계는 변하지 않음. 곤충은 제외. 식인동물 등 세력 소속이 아닌 적도 제외 [해석, 확인 필요]
  - 2026-12-20 사용자 결정: Anomaly 괴물(존재(Entities) 세력)도 포함. 망자(shambler) 같은 변이체도 여기에 넣는 것으로 해석 [해석, 확인 필요]. Anomaly DLC가 없으면 존재 세력이 게임에 없으므로 자연히 빠짐. 존재 세력에 일반 습격용 전투 편성이 있는지는 1.7 코드에서 확인 [추측]
  - 2026-12-20 사용자 결정: 참여 가능한 세력 중 2개부터 전부까지 랜덤 개수로 참여(예: 6개면 2~6개). 참여한 세력끼리 포인트는 균등 분배.
  - 2026-12-20 사용자 결정: 참여 가능한 세력이 1개 이하면 게임 기본 습격으로 대신함(10번과 같은 방식, 전체 포인트 [해석]).
  - 검토 필요(제안, 미결정): 문제 생기는 세력을 설정에서 뺄 수 있게 하기. 참고: 동맹과 같은 모습의 적이 나와 헷갈릴 수 있고, 제국처럼 강한 세력은 체감 난이도가 올라갈 수 있음.
- 오류 수정 (2026-12-20 게임 테스트): 인간형 폰을 비인간형 혼합 세력으로 옮길 때 `Faction.Notify_PawnJoined`가 "Humanlike pawn ... was added to non-humanlike faction" 오류 로그를 남김(로그만, 동작 영향 없음). → `SetFactionQuiet`가 옮기는 순간에만 `def.humanlikeFaction`을 켰다가 되돌림. 세력 정의·저장 데이터 변경 없음, 기존 저장의 숨은 세력도 그대로 사용.
- 오류 수정 (2026-12-21 게임 테스트, 이념 DLC 끔·영문·개발자 모드 시작에서 설정 창으로 발생): 습격 포인트가 낮으면 게임이 멈춤. 원인(IL 확인, 실제 게임 재현은 아직): 포인트를 세력 수로 나눈 몫이 너무 작으면 `FactionDef.MinPointsToGeneratePawnGroup(kind, parms)`가 고를 폰이 없어 `float.MaxValue`를 돌려주고, 그 값을 세력 포인트로 써서 폰 생성 반복이 끝나지 않음. → `GenerateMixed`가 parms 없이 최소 포인트를 구하고, 비정상 값(무한·10만 초과)이면 그 세력을 건너뛰고 경고 로그를 남김.
- 2026-12-21 사용자 결정: 나눈 포인트가 세력의 최소 편성 포인트보다 작으면 그 세력은 뺌(빼면 몫이 커지므로 더 뺄 세력이 없을 때까지 반복). 남은 세력이 1개 이하면 기존 규칙과 같이 전체 포인트로 게임 기본 습격(RaidEnemy)을 보냄. 코드: `IncidentWorker_RaidMixedFactions.RemoveUnaffordableSources`, `FireVanillaRaid`, `Patch_PawnGroupMakerUtility_GeneratePawns.MinPointsFor`.
- 오류 수정 (2026-12-21 게임 시작 시 설정 오류): `FrontierRaids_MixedHorde`에 `maxPawnCostPerTotalPointsCurve`가 없다는 Config error. → 자리표시 곡선 `(0, 10000)` 추가(편성은 자리표시라 동작 영향 없음).
- 남은 일: 게임 안 테스트(숨은 세력 생성, 메카·괴물이 다른 세력 소속으로 정상 동작하는지, 이념 DLC에서 세력 생성 오류 여부). 세력 제외 설정은 미결정.
