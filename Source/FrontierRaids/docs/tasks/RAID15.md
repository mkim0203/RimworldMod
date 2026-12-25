# Frontier Raids — 습격 15

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


** 메카
기지가치 10만이상일때부터 이벤트 발생 가능
메크링크 이식한 적대 포함된 습격
최대 5명 등장합니다.
메크링크 이식한 적대 폰은 의류 색상을 폰 본인이 좋아하는 색상으로 염색하여 등장합니다.
메크링크 이식한 폰은 사망시 아이템이 파괴 되도록 산성 화기 인공 신체 부품(Death acidifier) 이 장착된 상태로 등장하세요.

메크링크는 메카노이드를 조정할수 있기 때문에 메카노이드를 연결해서 습격에 참여합니다.

메크링크 1명당 메카노이드 구성. 기본 대여폭 6기준으로 구성합니다.
1. 밀리터 6
2. 밀리터 4, 리져너리 1
3. 센추리온1, 파라메딕1
4. 사이더 3
5. 파이크맨 3

메크링크 장착된 폰은 위 구성중 하나 택해서 구성됩니다.

습격구성후 습격포인트가 남은경우 일반 폰을 추가로 구성하여 습격 포인트를 체웁니다.

이습격은 외부에서 진입하는 습격으로 합니다. 수성포트 및 중앙드랍은 허용안함

---

## 작업 내역

- 등록 (2026-12-21 사용자): 요구사항 추가.
- 조사 (2026-12-21, 1.7 Def 확인): 대역폭 밀리터 1, 리져너리 2, 센추리온 5, 파라메딕 1, 사이더 2, 파이크맨 2 → 5개 구성 모두 합 6. 전투력(combatPower) 밀리터 45, 리져너리 150, 센추리온 250, 사이더 150, 파이크맨 110, 메카니터(Mechanitor_Basic) 85. 적 메카니터는 게임 규칙상 메카 지휘 기능(`MechanitorUtility.ShouldBeMechanitor`는 플레이어 세력만)이 없음.
- 해석:
  - "최대 5명"은 메카니터 수. 분대(메카니터 + 구성 하나, 구성은 랜덤)를 포인트가 허락하는 만큼 넣고 최소 1, 최대 5. 남은 포인트가 세력의 최소 편성 포인트 이상이면 그 세력의 일반 폰으로 채움.
  - "수성포트"는 드롭 포드로 보고, 진입은 가장자리 걸어 들어오기(`EdgeWalkIn`)만.
  - 세력은 습격 2, 3, 12와 같이 플레이어 적대 인간형 세력 중 균등 랜덤.
  - 메카는 메카니터와 같은 세력 습격자로 함께 움직임(지휘 연결은 게임에 없는 기능이라 표시만 없음).
  - 기지 가치는 현재 맵의 `wealthWatcher.WealthTotal`. 스토리텔러 발생만 제한하고, 설정 창 '지금 발생'·개발자 메뉴 수동 발생은 제한 없음(테스트용).
- 구현 (2026-12-21): `FrontierRaid_Mechanitor`(Biotech 필요, `minColonyWealth` 100000) + `IncidentWorker_RaidMechanitor`. 메카니터는 `Mechanitor_Basic`으로 만들고 메크링크(없으면 추가)·산성화 장치 이식, 선호색 염색. 폰 생성은 `Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator`로 전투 편성 결과를 바꿔치기.
- 변경 (2026-12-21 사용자): 구성 3을 "센추리온 1, 파라메딕 1"에서 "센추리온 1"로 변경(대역폭 5). 이유: 파라메딕은 메카를 고치지 못하고 습격 AI에서는 사람 치료도 하지 않음.
- 2026-12-21 사용자 결정: 메카니터가 죽으면 그 메카니터가 데려온 살아 있는 메카가 피아 구분 없이 공격하는 폭주 상태가 됨(게임의 BerserkMechanoid, 약 0.7~1일 뒤 회복). 게임 규칙상 적 메카니터에게는 지휘 연결이 없어서 `RaidPawnTask_MechanitorLink`가 짝을 저장(세이브 포함).
- 2026-12-21 사용자 결정: 메크링크를 가진 적대 폰 몸 중앙에 메크링크 아이템 아이콘(흰색) 표시(`SpecialistIconDrawer`).
- 2026-12-21 사용자 결정: 사망한 메카니터 시체에서 메크링크를 추출하지 못하게, 죽는 순간(최대 0.5초 안) 시체의 메크링크를 제거. 산성화 장치는 장비만 녹이고 이식물은 남기기 때문. `RaidPawnTask_MechanitorLink`에서 처리(메카가 다 죽어도 메카니터가 죽거나 떠날 때까지 유지). 다른 안(추출 메뉴만 막기)은 채택 안 함.
- 오류 수정 (2026-12-21 게임 테스트): 메카니터가 죽어도 메크링크 제거·메카 폭주가 안 됨. 원인: 게임은 죽은 폰을 Destroyed 상태로 만들고(시체 안에 남음), 맵 컴포넌트가 Destroyed 폰의 작업을 TickTask 전에 지웠음. → `FrontierRaidPawnTask.RunAfterDeath`를 추가해 이 작업은 죽은 뒤에도 실행. 같이 `SpecialistIconDrawer`에 `[StaticConstructorOnStartup]` 추가(텍스처 필드 경고).
- 2026-12-21 사용자 결정: 폭주한 메카 구분 표시. Biotech의 '통제 불능 메카' 효과(`EffecterDef MechUncontrolled` → `Mote_MechUncontrolled`, 몸 윤곽이 붉게 깜빡임)를 폭주 동안 붙임(`RaidPawnTask_MechUncontrolledEffect`). 폭주 시 화면 상단 메시지(키 `FrontierRaids_MechsBerserk`, 영문·한글).
- 2026-12-21 사용자 결정: 습격 인원이 많으면 아이콘이 잘 안 보여서, 메크링크 아이콘을 머리 위로 옮기고 뒤에 반투명 검은 원(게임 텍스처 `Things/Mote/CircleFlash`를 검게 칠함)을 깔음(`SpecialistIconDrawer.DrawOverheadWithBackground`). 다른 습격 아이콘은 그대로. → 같은 날 모든 습격 공통 설정으로 바뀜(COMMON.md).
- 변경 (2026-12-25 사용자 요청): 궤도·소행성(진공 맵)에서도 발생. 게임은 궤도에 궤도 진입 허용 세력(약탈자, 적대 제국·상인 길드)만 보내고, 진입도 가장자리 수송 포드(EdgeDrop)만 허용함(IL 확인: `FactionCanBeGroupSource`의 `arrivalLayerWhitelist`·`onlyAllowWhitelistedArrivals`). → 진공 맵에서는 EdgeDrop으로 진입(중앙 드랍은 여전히 없음), 땅 위는 그대로 걸어서. 메카니터 진공복은 게임이 생성 요청의 타일을 보고 자동으로 입힘(`PawnApparelGenerator.NeedVacuumResistance`). 기지 가치 10만 조건은 그 맵 기준 그대로.
- 오류 수정 (2026-12-26): Ideology와 Anomaly가 둘 다 없으면 메크링크 아이콘이 안 나오던 문제. 아이콘 그리기(`MapComponentUpdate`)가 Biotech·Royalty도 확인하게 함. 빌드 통과.
- 남은 일: 게임 안 테스트(메카가 함께 공격하는지, 포인트별 인원, 산성화 장치 동작).