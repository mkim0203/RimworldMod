# Frontier Raids — 습격 11: 아이템 탈취 - 구현 보류

> 공통 규칙과 미정 항목은 [COMMON.md](COMMON.md). 사용자 결정으로 보류 유지(2026-12-20). 아래는 요구사항 원문입니다.

아이템 탈취 습격

보호막 벨트 + 파괴용 망치 를 착용한 폰이 등장하여 일정시간 지난후 공격을 진행합니다.

등장한 폰은 고주스를 소지하고 있으며 공격 진행 시작시 고주스 사용후 정착지 침대를 부수고 아이템 탈취후 도망갑니다.

정착민은 공격을 하지 않고 침대와 아이템 탈취에 목적만 가지고 탈취합니다.

## 구현할 때 볼 것

- 대기 → 고주스 → 침대 파괴 → 탈취 → 도주 AI를 직접 만들어야 하고, 습격자의 반격도 막아야 함.
- 필요 DLC는 코어. 파괴용 망치가 브리치 도끼면 Ideology일 수 있음 [추측].
- 후보 클래스 [추측]: `Apparel_ShieldBelt`, `GoJuice`, `JobDefOf.Ingest`, `MeleeWeapon_BreachAxe`, `LordJob_Steal`, `LordJob_AssaultColony`, `Building_Bed`.
