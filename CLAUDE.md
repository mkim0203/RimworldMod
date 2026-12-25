# 림월드 모드 작업

RimWorld 1.7용 C#/Harmony 모드 모음입니다. 답변은 한국어로 합니다.

@docs/AGENT.md

## 꼭 지킬 것
- 커밋·푸시는 사용자가 요청할 때만 합니다.
- 게임 안 테스트는 사용자가 직접 합니다. 코드를 고친 뒤에는 빌드 오류만 확인합니다.
- 새 기능 요청에 빠진 요구사항이 있으면 추천안과 함께 한 번에 묻고 시작합니다.
- 게임 화면에 보이는 문구는 번역 키로 만들고 영문·한글을 함께 추가합니다.

## 빌드 (Frontier Raids)
dotnet build "Source/FrontierRaids/FrontierRaids.1.7.csproj" -v m -nologo

빌드하면 게임 Mods 폴더로 자동 복사됩니다. Visual Studio 2022로는 빌드할 수 없습니다.
