# FEAT02 코드 위치

> 경로는 `Source/SquadOrders/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `Patch_TakeDrugTogether.cs` | `Patch_TakeDrugTogether` | `Pawn_InventoryTracker.GetGizmos` 뒤에 버튼 추가, 메뉴(`OpenMenu`), 복용(`TakeTogether`, `DrugToTake`) |
| `DrugEffects.cs` | `DrugEffects` | 약물↔약효 연결(`EnsureBuilt`, `TryGetDrug`), 사용 중 확인(`IsActive`), 남은 비율(`Remaining`) |
| `Patch_DrugIcons.cs` | `Patch_DrugIcons` | `PawnUIOverlay.DrawPawnGUIOverlay` 뒤에 아이콘 그리기(`DrawIcon`), 1초마다 약효 갱신(`IconsFor`) |

## 확인한 게임 코드 (IL)

- `Pawn_InventoryTracker.GetGizmos`: 기본 약물 버튼은 한 명만 선택하고 소집했을 때만 나옴.
- `FoodUtility.WillIngestFromInventoryNow` / `IngestFromInventoryNow`: 복용 가능 확인 / 소지품에서 복용 명령.
- `Selector.SelectedPawns`는 공용 임시 목록을 다시 채우므로 버튼 코드에서는 `SelectedObjectsListForReading`을 씀.
- `GUI.DrawTextureWithTexCoords`: 텍스처 좌표 y=0이 아래쪽.