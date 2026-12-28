# FEAT03 코드 위치

> 경로는 `Source/AnimaPilgrims/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `PilgrimGraves.cs` | `PilgrimGraves`(`LordJob_AnimaPilgrims.Graves`, 저장함) | 60틱마다 시신·무덤 찾기(`Update`), 무덤 기도 진행(`UpdatePrayer`, `Gather`, `Pending`, `Praying`), 기도 자리(`PrayJob`), 매장 작업(`BuryJob`), 무덤 자리(`GraveCell`, `CanDig`), 출발 미루기(`BurialLeft`) |
| `PilgrimGraves.cs` | `JobDriver_PilgrimBury` | 구덩이 파기 → 시신 옮기기 → 묻기 |
| `JobDrivers_Pilgrim.cs` | `JobDriver_PilgrimPray` | `AnimaPilgrims_GravePray`면 무덤 기도가 끝날 때까지 |
| `JobGivers_Pilgrim.cs` | `JobGiver_PilgrimUrgent`, `JobGiver_PilgrimCamp`, `JobGiver_PilgrimPray` | 무덤 기도와 떠나기 전 매장 / 머무는 동안 매장 / 무덤 기도 전 나무 기도 미루기 |
| `LordJob_AnimaPilgrims.cs` | `LordJob_AnimaPilgrims` | `UpdatePhase`에서 `Graves.Update` 호출 |

## 확인한 게임 코드 (IL)

- `StoreUtility.TryFindBestBetterNonSlotGroupStorageFor`: 무덤의 세력이 운반하는 쪽과 같아야 함. 세력 없는 무덤에는 정착민이 시신을 넣지 않음.
- `Building_Grave.TryAcceptThing`: 시신을 옮겨 담고 그림을 갱신함. `Notify_HauledTo`는 정착민용 기록이라 부르지 않음.
- `Grave` Def: `artificialForMeditationPurposes`가 false라 영혼나무의 인공 건물에 들어가지 않음.
