# Until I Return 작업 요약 (CONTEXT)

| 항목 | 값 |
|---|---|
| 게임 안 이름 | Until I Return / 돌아올 때까지 |
| packageId | `mhkim.untilireturn` (Harmony, Royalty, Anima Pilgrims, Frontier Raids 필요) |
| 게임 버전 | RimWorld 1.7 |
| 프로젝트 | `Source/UntilIReturn/UntilIReturn.1.7.csproj` (`net10.0`). `Build/`의 AnimaPilgrims.dll과 FrontierRaids.dll을 참조하므로 두 모드를 먼저 빌드 |
| 배포 폴더 | `Build/UntilIReturn/` (About, 1.7/Defs, 1.7/Assemblies, Textures, Languages) |
| 언어 | 영어, 한국어. 조사는 `(이)가`, `(은)는`, `(을)를`, `(와)과` 순서로 써야 게임이 바꿔 줌 |

## 빌드

```
dotnet build "Source/UntilIReturn/UntilIReturn.1.7.csproj" -v m -nologo
```

빌드하면 `RimWorld\Mods\UntilIReturn`으로 자동 복사됩니다.