# Anima Pilgrims 작업 요약 (CONTEXT)

| 항목 | 값 |
|---|---|
| packageId | `mhkim.animapilgrims` (Harmony, Royalty 필요) |
| 게임 버전 | RimWorld 1.7 |
| 네임스페이스 | `AnimaPilgrims` |
| 프로젝트 | `Source/AnimaPilgrims/AnimaPilgrims.1.7.csproj` (`net10.0`) |
| 배포 폴더 | `Build/AnimaPilgrims/` (About, 1.7/Defs, 1.7/Assemblies, Languages) |
| 언어 | 영어, 한국어, 중국어 간체·러시아어(2026-12-30, 용어는 게임 공식 언어 파일 기준, 러시아어는 `{0}`을 주격 자리에만 씀) |

## 빌드

```
dotnet build "Source/AnimaPilgrims/AnimaPilgrims.1.7.csproj" -v m -nologo
```

빌드하면 `RimWorld\Mods\AnimaPilgrims`로 자동 복사됩니다. 코드 파일 목록은 `tasks/FEAT01_CODE.md`에 있습니다.