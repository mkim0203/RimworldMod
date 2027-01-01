# Nomad Village 작업 요약 (CONTEXT)

| 항목 | 값 |
|---|---|
| packageId | `mhkim.nomadvillage` (Harmony 필요, DLC 불필요) |
| 게임 버전 | RimWorld 1.7 |
| 네임스페이스 | `NomadVillage` |
| 프로젝트 | `Source/NomadVillage/NomadVillage.1.7.csproj` (`net10.0`) |
| 배포 폴더 | `Build/NomadVillage/` (About, 1.7/Defs, 1.7/Assemblies, Languages) |
| 언어 | 영어, 한국어. 번역 키는 `NomadVillage_`로 시작 |

## 빌드

```
dotnet build "Source/NomadVillage/NomadVillage.1.7.csproj" -v m -nologo
```

빌드하면 `RimWorld\Mods\NomadVillage`로 자동 복사됩니다. 식량·사냥·치료·수리 코드는 영혼나무 순례자(`Source/AnimaPilgrims`)의 것을 옮겨 고친 것입니다. 코드 파일 목록은 `tasks/FEAT01_CODE.md`에 있습니다.