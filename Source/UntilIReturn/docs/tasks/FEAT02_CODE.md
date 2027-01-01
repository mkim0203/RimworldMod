# ⚠️ 스포일러 주의

# FEAT02 코드 위치

`StoryYears.cs`(`Story`의 partial, 저장 키도 함께): `BeginYears`, `YearsTick`(`Act`별), `NextLesson`/`StartLesson`, `PenitentTick`/`FugitiveTick`/`CopyTick`, `LateAnswer`(대화의 답), `LateAttacked`, `Judge`(점수), `ReturnChild`/`ReturnHostile`, `Pulse`(아이의 힘), `OfferChoice`/`ResolveFinal`, `EndStory`, `ExposeYears`.

`StoryBranches.cs`(같은 partial): `PlanBranch`, `StartBranch`/`BranchTick`, `FeverTick`, `StartPlea`/`Notify_Plea`/`LordJob_Plea`, `StartSprouts`/`PullSprout`/`PaleSprout`, `SpoonTick`, `StrayTick`(밖에 둔 상자), `TraceTick`, `Ready`(위협 대기 한도), `ExposeBranches`.

- `LordJob_Stranger.CreateGraph`에 행동이나 전환을 더할 때는 맨 뒤에 넣음(저장파일이 순서 번호로 기억).
- 대화: `Conversation.OpenLate`. 마지막 편지: `ChoiceLetter_Final`. 모조 상자: `SealedBox.cs`의 `CopyBox`. 정착지 안에 머무름: `LordToil_StrangerHide`.
- 1년 차에서 넘어오는 곳: `Story.ResolveDawn`(Stay), `Story.Finish`, `Story.SettledTick`.
- 연출: `StoryScenes.cs`(같은 partial): `StartScene`/`SceneTick`/`Collapse`(걸어와 쓰러짐), `SendPorter`/`PorterArrived`/`LordJob_WalkIn`(놓고 감), `NewsTick`(담요, 소문), `FarewellTick`. 끝맺음은 `StoryYears.cs`의 `FinishFarewell`. 옷은 `StrangerMaker.DressWell`.
- 확인한 게임 코드: `RestUtility.IsValidBedFor`(침대 세력이 본인 세력이나 `HostFaction`과 같아야 함), `Pawn_GuestTracker.SetGuestStatus`(Guest는 Lord를 유지함).
