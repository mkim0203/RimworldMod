# FEAT01 코드 위치

> 경로는 `Source/SquadOrders/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `FloatMenuOptionProvider_EquipEach.cs` | `FloatMenuOptionProvider_EquipEach` | 메뉴(`GetOptions`), 일반·특제 묶기(`BaseDefOf`, `FamilyOf`), 후보 찾기(`Candidates`, `InSearchArea`), 착용 가능 확인(`CanUseWeapon`, `CanTake`), 배정과 명령(`EquipEach`) |

## 확인한 게임 코드 (IL)

- `FloatMenuMakerMap.Init`: `FloatMenuOptionProvider` 하위 클래스를 모두 자동 등록함(패치 불필요).
- `FloatMenuOptionProvider_Equip.GetSingleOptionFor`: 기본 착용 메뉴. `Multiselect`가 false라 여러 명 선택 때는 안 나옴. 착용 조건은 여기 것을 따름.
- `FloatMenuMakerMap.GetAutoTakeOption`: 자동 선택이 아닌 항목이 하나라도 있으면 이동 대신 메뉴가 열림.
- 특제 무기는 별도 Def(`{이름}_Unique`, Odyssey).