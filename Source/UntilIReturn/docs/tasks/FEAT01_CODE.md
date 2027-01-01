# ⚠️ 스포일러 주의

# FEAT01 코드 위치

> 경로는 `Source/UntilIReturn/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `Story.cs` | `Story` (GameComponent, 저장됨) | 진행 전체. `Begin`, `GameComponentTick`(60틱, `Phase`별), `Track`(상자 위치·되찾기), `ClaimsTick`, `SendStranger`, `CheckStranger`, `ElderTick`, `HandedTo`, `Refuse`/`Refused`, `DeadlineTick`/`Wake`, `BeginLost`/`Retaliate`/`RecoveryTick`, `FireRaid`, `VigilTick`/`OwnerHere`/`ResolveDawn`, `SettledTick`, `Finish`, `SkipWait` |
| `Story.cs` | `Patch_WorldPawns_PassToWorld` | 떠난 주인을 게임이 지우지 않게 함(다시 찾아올 수 있어야 해서) |
| `SealedBox.cs` | `SealedBox`, `BoxEffects` | 상자 표시·쪽지·억지로 열기, 증상(`Tick`), 깨어남(`Wake`), 멀리서 미치는 효과(`Distant`) |
| `Strangers.cs` | `StrangerMaker` | 인물 생성(`Generate`), 단서 맞추기(`Shape`), 특징 후보(`Traits`) |
| `Strangers.cs` | `LordJob_Stranger`, `LordToil_Stranger*`, `JobGiver_TakeBox`, `JobGiver_GoNearBox` | 기다림·접근·숨음·절도·밤샘. 메모로 전환 |
| `Conversation.cs` | `Conversation`, `ChoiceLetter_Dawn` | 대화 창, 새벽의 선택 편지 |
| `Jobs.cs` | `JobDriver_TalkStranger`, `JobDriver_HandOver`, `JobDriver_ForceOpen` | 정착민 작업 |
| `UntilIReturnMod.cs` | `UntilIReturnMod`, `StoryDefOf` | 설정 창, Def 참조 |
| `DebugActions_UntilIReturn.cs` | | 개발자 메뉴: 지금 시작, 기다리는 시간 건너뛰기 |

- 다른 모드에서 쓰는 것: `PilgrimUtility`(`GetFaction`, `FindTree`, `TryFire`, `AnyVisit`, `JobOf`), `PilgrimStory.Current.Elder`, `FrontierRaidUtility`(`forcedFaction`, `RequiredModsActive`), `FrontierRaidsMod.Settings.IsEnabled`. 이름이 바뀌면 이 모드도 다시 빌드.
- 확인한 게임 동작: `LordToil.ExtraFloatMenuOptions(대상, 선택한 폰)`으로 우클릭 메뉴 추가. `LanguageWorker_Korean`은 `(이)가` 형태만 바꾸고 `이(가)`는 그대로 둠.