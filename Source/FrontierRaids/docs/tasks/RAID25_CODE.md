# 습격 25 코드 위치: 밀렵꾼

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

모두 `Raids/IncidentWorker_RaidPoachers.cs`

| 클래스 | 주요 메서드 / 역할 |
|---|---|
| `IncidentWorker_RaidPoachers` | `EnoughAnimals`/`AlreadyHere`(발생 조건), `TryExecuteWorker`, `SpawnHuman`(떠난 밀렵꾼 재사용), `FitToReturn`(다시 데려올 수 있는지, 습격 24도 씀), `GetOrCreateFaction`(재사용 + 중립으로 되돌림), 인원 상수 |
| `PoacherUtility` | `IsPrey`(지금 노릴 대상), `IsHuntable`(동물 수 세기), `SpawnMuffalo`, `LoadedCorpses`, `TryFindEntry` |
| `LordJob_Poachers` | 진행 상태와 저장, 수치는 맨 위 상수. `LordJobTick`(1초마다, 떠나는 조건), `UpdateTargets`/`FindPrey`(조별 사냥감), `CollectDeadPrey`, `StartTameHunt`, `CheckAttackedByPlayer`/`BecomeHostile`, `finishing`(사체만 싣고 떠남), `MuffaloFor`(운반자별 머팔로), `ActiveMuffalo`/`Notify_Loaded`/`BringMuffalos`(머팔로 교대), `Notify_PawnLost`(나간 머팔로의 사체 제거), `guards`/`FollowTarget`(호위) |
| `LordToil_Poachers`, `LordToil_PoachersLeave` | 임무 지정(가득 찬 머팔로는 `ExitMapBest`), 전원 퇴장 |
| `JobGiver_PoacherFight`, `JobGiver_PoachHunt`, `JobGiver_LoadPoachedCorpse`, `JobGiver_PoacherFollow` | 교전, 사냥, 싣기, 따라가기·대기 |
| `JobDriver_LoadPoachedCorpse` | A 사체를 B 머팔로 소지품에 넣음. 게임의 `GiveToPackAnimal` 대신 쓰며 무게 제한 없음 |

- Def: `FrontierRaid_Poachers`, 세력 `FrontierRaids_Poachers`, `1.7/Defs/DutyDefs/FrontierRaids_PoacherAI.xml`. 번역 키 `FrontierRaids_Poachers*`.

## 확인한 게임 동작

- `Pawn.ExitMap`: `Lord.Notify_PawnLost`를 부른 뒤 `WorldPawns.PassToWorld`. 소지품이 남으므로 나갈 때 사체를 직접 없앰.
- `Pawn.DropAndForbidEverything`: 죽은 머팔로의 사체가 다시 나오는 이유.
- `Animal.xml` 생각 트리는 `LordDuty`를 기본 욕구보다 먼저 봄 → 머팔로에도 임무를 줄 수 있음.
- `Faction.Notify_MemberTookDamage`/`Notify_MemberDied`: 맞은 쪽이 플레이어 세력이면 바로 끝남 → 중립 폰이 플레이어 동물을 죽여도 관계가 그대로. 숨은 세력은 `HasGoodwill`이 false.
- `Building_Door.PawnCanOpen`은 마지막에 `GenAI.MachinesLike(문 세력, 폰)`로 판단. `Pawn.FenceBlocked`는 `Roamer` 동물만 true.
- `PawnGenerator.RedressPawn`: 종류를 바꾸고 옷·소지품·무기·욕구를 새로 함. 기술은 다시 정하지 않음. `IsValidCandidateToRedress`는 같은 종족·세력만, 사망·쓰러짐·출혈은 제외, `canGeneratePawnRelations: false`면 가족이 있는 폰도 제외.
