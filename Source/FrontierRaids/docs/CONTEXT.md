# Frontier Raids 작업 요약 (CONTEXT)

> 목적: 모드 전체 구조·빌드·문서 규칙만 담습니다. 습격별 코드와 메모는 습격별 파일에 있습니다.
> 2026-12-20 사용자 결정으로 축소: 클래스 메모·게임 코드 조사 내용은 `tasks/RAIDnn_CODE.md`와 `tasks/COMMON_CODE.md`로, 미정 항목·불일치와 공통 발동 규칙 요약은 `tasks/COMMON.md`로, 보류 습격(6, 11) 검토는 `tasks/RAID06.md`·`RAID11.md`로 옮김.

## 0. 어디서 시작하나

- 습격 목록·상태·파일 연결: [TASK.md](TASK.md) (요구사항 `tasks/RAIDnn.md`, 코드 위치 `tasks/RAIDnn_CODE.md`)
- 공통 코드(부모 클래스, 염색, 설정, 여러 습격이 쓰는 패치): [tasks/COMMON_CODE.md](tasks/COMMON_CODE.md)
- 공통 규칙·결정: [tasks/COMMON.md](tasks/COMMON.md)
- 작업 방식·문서 갱신 규칙: `docs/AGENT.md`, `docs/DEVELOPMENT_RULES.md` (저장소 루트)

## 1. 모드 기본 정보 [확인됨]

| 항목 | 값 |
|---|---|
| packageId | `mhkim.frontierraids` (Harmony `brrainz.harmony` 선행) |
| 게임 버전 | RimWorld 1.7 전용 (`About.xml` supportedVersions 1.7) |
| 네임스페이스 | `FrontierRaids` |
| 프로젝트 | `Source/FrontierRaids/FrontierRaids.1.7.csproj` (솔루션 `RimworldMod.sln`에 포함) |
| 타깃 | `net10.0`, `LangVersion latest`, `Nullable disable` |
| 출력 경로 | `Build/FrontierRaids/1.7/Assemblies/FrontierRaids.dll` (2026-12-20 Build 폴더로 정리) |

## 2. 폴더 구조 [확인됨]

```
림월드 모드 작업/
├─ RimworldMod.sln                 # BabAndJam, BabAndJam.1.7, FrontierRaids.1.7
├─ docs/AGENT.md, DEVELOPMENT_RULES.md, PROJECT.md   # 공통 규칙
├─ Build/                          # 모드별 배포 폴더 (Assemblies만 gitignore)
│  ├─ BabAndJam/  About/, 1.6/Assemblies/, 1.7/Assemblies/
│  └─ FrontierRaids/
│     ├─ About/About.xml
│     ├─ 1.7/Assemblies/ (빌드 결과), 1.7/Defs/IncidentDefs/, 1.7/Defs/FactionDefs/, 1.7/Defs/WorldObjectDefs/ (Def 문구는 영문)
│     └─ Languages/English/Keyed/, Languages/Korean (한국어)/Keyed/, DefInjected/ (2026-12-20 다국어, DEVELOPMENT_RULES 18~22)
└─ Source/FrontierRaids/
   ├─ FrontierRaids.1.7.csproj
   ├─ *.cs                         # 공통 클래스 (COMMON_CODE.md)
   ├─ Raids/                       # 습격별 워커
   ├─ Patches/                     # Harmony 패치
   ├─ README.md                    # 플레이어용 설명 (사용자가 직접 작성)
   └─ docs/
      ├─ TASK.md                   # 습격 목록(색인)
      ├─ CONTEXT.md                # 이 문서
      └─ tasks/COMMON.md, COMMON_CODE.md, RAIDnn.md, RAIDnn_CODE.md
```

## 3. 빌드 방법 [확인됨]

```
dotnet build "Source/FrontierRaids/FrontierRaids.1.7.csproj" -v m -nologo
```
- 대상은 RimWorld 1.7(Waylith, `net10.0`). Visual Studio 2022 17.11은 net10을 빌드할 수 없음(NETSDK1045), VS 2026 또는 `dotnet` CLI 사용.
- 참조 DLL (경로 하드코딩): `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll`, `UnityStubs.dll`, Harmony `...\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll`. 모두 `Private=false`라 출력 폴더에 복사되지 않음.
- 결과: `Build/FrontierRaids/1.7/Assemblies/FrontierRaids.dll`. 빌드 후 csproj의 `CopyToRimWorldMods` 타깃이 `Build/FrontierRaids` 전체를 `RimWorld\Mods\FrontierRaids`로 복사(덮어쓰기, 지우지는 않음, 2026-12-20).
- 참조에 `Waylith.dll`도 있음(Material 등 사용).

## 4. 게임 코드 확인 방법

- 이 PC에는 디컴파일 소스가 없음. 스크래치 폴더의 리플렉션 도구로 시그니처와 메서드의 호출 목록(IL)만 봄.
- 필요한 클래스·메서드 이름을 먼저 정하고 그것만 확인합니다(AGENT.md "게임 원본 코드 읽기").

## 5. 기록 규칙 요약 (자세한 것은 AGENT.md)

- TASK.md: 상태 한 단어. `tasks/RAIDnn.md` 맨 아래 "작업 내역": 구현·결정·남은 일.
- `tasks/RAIDnn_CODE.md` / `COMMON_CODE.md`: 코드 파일·클래스·주요 메서드와 클래스 메모.
- CONTEXT.md: 모드 전체 구조·빌드 방법이 바뀔 때만.
- README.md는 사용자가 직접 씁니다(수정하지 않음).