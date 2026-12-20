namespace FrontierRaids
{
    // 습격 8: 습격자 딱 1명이 등장 직후 생체변이 파동기를 사용한 뒤 일반 공격을 합니다. (Anomaly 필요)
    public class IncidentWorker_RaidBiomutationPulser : IncidentWorker_RaidArtifactUser
    {
        protected override string ArtifactDefName => "BiomutationPulser";
    }
}
