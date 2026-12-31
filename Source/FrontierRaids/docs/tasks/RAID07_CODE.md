# 습격 7·8 코드 위치: 정신 파동기, 생체변이 파동기

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidArtifactUser.cs` | `IncidentWorker_RaidArtifactUser`(7·8 부모) | `TryExecuteWorker`(1명 제한 `limitToSingleHumanlike` 켬), `ResolveRaidStrategy`(`ImmediateAttack`), `ApplyRaidEffect` |
| `Raids/IncidentWorker_RaidPsychicAnimalPulser.cs` | `IncidentWorker_RaidPsychicAnimalPulser` | `ApplyRaidEffect`(`ManhunterPack` 1회) |
| `Raids/IncidentWorker_RaidBiomutationPulser.cs` | `IncidentWorker_RaidBiomutationPulser` | 파동기 종류만 지정 |
| `RaidPawnTask_UseArtifact.cs` | `RaidPawnTask_UseArtifact` | `TickTask`(`Wait_Combat` 후), `UseNow`(발밑에 파동기를 만들어 `CompUsable.UsedBy`) |

- Def: `FrontierRaid_PsychicAnimalPulser`(`PsychicAnimalPulser`), `FrontierRaid_BiomutationPulser`(`BiomutationPulser`).
