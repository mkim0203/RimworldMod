# 기술 테스트 (Enemy Tactics) 작업 요약 (CONTEXT)

| 항목 | 값 |
|---|---|
| packageId | `mhkim.enemytactics` (Harmony 필요, DLC 필요 없음) |
| 게임 버전 | RimWorld 1.7 |
| 네임스페이스 | `EnemyTactics` |
| 프로젝트 | `Source/EnemyTactics/EnemyTactics.1.7.csproj` (`net10.0`) |
| 배포 폴더 | `Build/EnemyTactics/` (About, 1.7/Assemblies, Languages) |
| 언어 | 영어, 한국어 |

## 빌드

```
dotnet build "Source/EnemyTactics/EnemyTactics.1.7.csproj" -v m -nologo
```

빌드하면 `RimWorld\Mods\EnemyTactics`로 자동 복사됩니다. 설정 클래스는 `EnemyTacticsMod.cs`의 `EnemyTacticsSettings`입니다.
