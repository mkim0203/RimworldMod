# Frontier Raids — 공통 규칙

> TASK.md에서 분리한 공통 부분입니다. 원문 그대로 옮겼습니다.




다양한 습격은 습격 중간 포인트가 5,000점 이상일때 발생합니다.

중간 포인트 = 초기값 + 부의 포인트 + 폰의 총 포인트 이며 습격 적응 요인, 위협규모(습격 비율%), 이야기꾼 팩터 연산제외한 포인트입니다.
**Visible Raid Points** (`visibleraidpoints.1trickPwnyta`, Workshop ID `2562730174`)의 소스에는 위협 포인트 세부 내역 기능을 사용해서 진행하세요. 버전 1.6사용해서 진행하세요.





### 모드 옵션 설정
각 습격은 수동으로 발생할수 있게 이벤트 호출 기능을 추가해주세요
각 습격은 이벤트 발생 on/off 체크 박스 기능 추가해주세요
DLC가 포함되어 있지 않으면 해당습격은 기본값 off로 설정

---

## 결정 사항

- 2026-12-20: 습격 문서의 "5%"는 습격에 등장한 폰 숫자의 5%입니다(발생 확률이 아님).
- 2026-12-20: 필요한 DLC가 없는 습격은 on/off 기본값이 off입니다. 습격별 필요 DLC는 CONTEXT.md 5번 표를 봅니다.
- 2026-12-20: 위 "중간 포인트 5,000점 이상일 때 발생" 제약을 없앱니다. 포인트와 상관없이 습격이 발생할 수 있습니다. 그래서 중간 포인트 계산(Visible Raid Points 1.6 사용, 초기값 포함 공식)도 발동 조건으로는 쓰지 않습니다 [해석].
- 2026-12-20: 각 습격은 게임 습격 종류(`IncidentDef`)로 등록합니다. 언제 어떤 습격이 날지는 이야기꾼이 고릅니다. 수동 발생 버튼과 on/off 설정도 이 습격 종류를 대상으로 합니다.

## 작업 내역

- 구현 (2026-12-20): 공통 뼈대. 습격별 IncidentDef(`Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`, 부모 `FrontierRaidBase`), 설정 창(습격별 on/off 체크박스 + "지금 발생" 버튼), DLC 확인(`FrontierRaidExtension.requiredPackageIds`), 폰 지연 작업(`MapComponent_FrontierRaids`).
- 결정 (2026-12-20 사용자): 습격 빈도는 게임 습격 비율을 따름 → baseChance 7.4(기본 적대 습격과 같은 값) [해석]. 꺼진 습격은 수동 발생 버튼도 비활성화.
- 결정 [해석]: DLC 없는 습격은 체크박스를 잠그고 off로 고정.
- 결정 (2026-12-20 사용자): 모드 습격 전체를 합친 빈도가 기본 습격과 비슷하게. → `IncidentWorker_FrontierRaid.BaseChanceThisGame`에서 7.4를 켜진 모드 습격 수로 나눔.
- 남은 일: 게임 안에서 설정 창 확인.
- 추가 (2026-12-20 사용자): 개발자 메뉴 "Frontier Raids" → "Execute frontier raid with points..." → 습격 → 포인트(기본 게임 `DebugActionsUtility.PointsOptions(true)` 목록) 순으로 골라 현재 맵에 실행(`DebugActions_FrontierRaids`, `FrontierRaidUtility.Execute`). 테스트용이라 설정에서 꺼 둔 습격도 실행 가능(목록에 "(꺼짐)" 표시), DLC 없는 습격은 목록에서 뺌.
- 추가 (2026-12-20 사용자): 설정 창 각 줄에 필요한 DLC 아이콘(`ExpansionDef.Icon`, 24px, DLC 꺼짐이면 흐리게, 마우스 오버 시 DLC 이름) 표시. 꺼진 습격의 "지금 발생" 버튼은 흐리게(알파 0.35, 회색 글자) 그리고 클릭 불가.
