using System.Collections.Generic;
using Verse;

namespace FrontierRaids
{
    // 습격 IncidentDef에 붙이는 확장 정보. 설정 창의 목록, DLC 확인, 편지 문구에 사용합니다.
    public class FrontierRaidExtension : DefModExtension
    {
        public int raidNumber;
        public List<string> requiredPackageIds = new List<string>();
        public string letterExtraText;

        // 스토리텔러가 이 습격을 고르려면 필요한 맵 기지 가치(0이면 제한 없음). 수동 발생(설정 창·개발자 메뉴)은 제한 없음.
        public float minColonyWealth;

        // 엔딩 포함 여부. 습격마다 XML에 둘 다 적습니다.
        // endingDay7Candidate: 엔딩 7일차 대규모 습격(3개 연속)의 후보인지(GameComponent_EndingRaid).
        // allowDuringEnding: 엔딩 진행 중 일반 습격 대신 나올 수 있는지(Patch_ThreatsGenerator_MakeThreat).
        public bool endingDay7Candidate = false;
        public bool allowDuringEnding = true;
    }
}
