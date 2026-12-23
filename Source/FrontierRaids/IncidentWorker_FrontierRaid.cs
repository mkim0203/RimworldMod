using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 모든 Frontier Raids 습격의 공통 부모. 기본 적대 습격을 그대로 만들고,
    // 폰이 도착한 뒤 ApplyRaidEffect에서 습격별 변형을 적용합니다.
    public abstract class IncidentWorker_FrontierRaid : IncidentWorker_RaidEnemy
    {
        protected FrontierRaidExtension Extension => def.GetModExtension<FrontierRaidExtension>();

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            if (!FrontierRaidUtility.RequiredModsActive(def))
            {
                return false;
            }

            if (!FrontierRaidsMod.Settings.IsEnabled(def))
            {
                return false;
            }

            if (!FrontierRaidUtility.ColonyWealthEnough(def, parms.target as Map))
            {
                return false;
            }

            return base.CanFireNowSub(parms);
        }

        // XML의 baseChance(기본 적대 습격과 같은 7.4)를 켜진 모드 습격 수로 나눕니다.
        // 그래서 모드 습격 전체를 합친 빈도가 기본 습격 하나와 비슷해집니다.
        public override float BaseChanceThisGame
        {
            get
            {
                int enabledCount = FrontierRaidUtility.AllRaidDefs().Count(d => FrontierRaidsMod.Settings.IsEnabled(d));
                return base.BaseChanceThisGame / System.Math.Max(1, enabledCount);
            }
        }

        protected override void PostProcessSpawnedPawns(IncidentParms parms, List<Pawn> pawns)
        {
            base.PostProcessSpawnedPawns(parms, pawns);
            Map map = parms.target as Map;
            if (map != null && pawns != null && pawns.Count > 0)
            {
                ApplyRaidEffect(parms, map, pawns);
            }
        }

        // 수동 발생이 실패했을 때 보여 줄 이유. 없으면 공통 문구만 나옵니다.
        public virtual string ManualFailReason(Map map)
        {
            return null;
        }

        protected abstract void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns);

        protected override string GetLetterLabel(IncidentParms parms)
        {
            return def.LabelCap + ": " + base.GetLetterLabel(parms);
        }

        protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
        {
            string text = base.GetLetterText(parms, pawns);
            // 편지 추가 문구는 번역 키 FrontierRaids_LetterExtra_<defName> (Languages/*/Keyed). 키가 없으면 XML의 letterExtraText.
            string key = "FrontierRaids_LetterExtra_" + def.defName;
            string extra = key.CanTranslate() ? key.Translate().ToString() : Extension?.letterExtraText;
            return extra.NullOrEmpty() ? text : text + "\n\n" + extra;
        }
    }
}
