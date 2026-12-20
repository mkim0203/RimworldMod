using System.Collections.Generic;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    public class FrontierRaidsSettings : ModSettings
    {
        // 사용자가 직접 바꾼 값만 저장합니다. 없으면 DLC 유무로 기본값을 정합니다.
        public Dictionary<string, bool> raidEnabled = new Dictionary<string, bool>();

        public bool IsEnabled(IncidentDef def)
        {
            if (!FrontierRaidUtility.RequiredModsActive(def))
            {
                return false;
            }

            return !raidEnabled.TryGetValue(def.defName, out bool enabled) || enabled;
        }

        public void SetEnabled(IncidentDef def, bool enabled)
        {
            raidEnabled[def.defName] = enabled;
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref raidEnabled, "raidEnabled", LookMode.Value, LookMode.Value);
            if (raidEnabled == null)
            {
                raidEnabled = new Dictionary<string, bool>();
            }
        }
    }
}
