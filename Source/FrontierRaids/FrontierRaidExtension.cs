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
    }
}
