
- 저장 경고 대응 (2026-12-20 게임 테스트): 저장 시 `Thing_Human… is referenced (xml node name: otherPawn) but is not deep-saved` 경고. 게임 코드 확인 결과 바꿔치기(습격 4, 13)의 원래 폰 버리기는 관계를 양쪽 모두 지우므로 직접 원인으로 확정하지 못함(해당 저장 파일이 디스크에 없어 상대 폰 확인 불가). → `Patch_GameDataSaveLoader_SaveGame`이 저장 직전 버려진 폰을 가리키는 관계·기억을 지우고 로그를 남김. 바꿔치기도 버리기 전에 남은 습격자의 기억에서 원래 폰을 지우도록 보강. 이미 저장된 파일은 불러올 때 게임이 상대 없는 관계를 스스로 지움(경고 1회).
- 레이드 포인트 표시 모드 호환 (2026-12-20 사용자 요청): Visible Raid Points 전용 호환 패치(`Patch_VisibleRaidPoints_Compat`). 이 모드 습격은 그 모드의 '적대 습격' 설정을 따름. 포인트 표시 모드마다 습격 종류 판정이 달라 모든 모드를 한 번에 맞추는 방법은 없음.
