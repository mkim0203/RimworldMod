using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 습격 1: 원거리 무기를 든 습격 폰 중 5%(최소 1명, 최대 10명)의 무기를 파괴하고
    // 옵션이 랜덤인 특제 무기(Odyssey 고유 무기)로 바꿉니다. 그 폰은 산성화 장치(Death acidifier)를 이식하고
    // 입은 옷을 본인 선호색으로 염색합니다. (Odyssey 필요)
    public class IncidentWorker_RaidUniqueWeapon : IncidentWorker_FrontierRaid
    {
        private const float SelectFraction = 0.05f;
        private const int MaxSelected = 10;
        private const string UniqueSuffix = "_Unique";

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        // 2026-12-20 사용자 요청: 특제 무기는 원거리만이라 근접 전용 편성(예: 부족 근접 편성)은 뽑지 않음(습격 2와 같은 방식).
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.requiredGroup = Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.HasRangedKind;
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.requiredGroup = null;
            }
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            List<ThingDef> uniqueWeapons = DefDatabase<ThingDef>.AllDefs
                .Where(d => d.IsRangedWeapon && d.HasComp(typeof(CompUniqueWeapon)))
                .ToList();
            if (uniqueWeapons.Count == 0)
            {
                return;
            }

            List<Pawn> candidates = pawns.Where(IsCandidate).ToList();
            if (candidates.Count == 0)
            {
                return;
            }

            int count = Mathf.Clamp(Mathf.RoundToInt(pawns.Count * SelectFraction), 1, MaxSelected);
            foreach (Pawn pawn in candidates.InRandomOrder().Take(count))
            {
                ReplaceWeapon(pawn, uniqueWeapons);
                InstallDeathAcidifier(pawn);
                FrontierRaidUtility.DyeApparelFavoriteColor(pawn);
            }
        }

        // 원거리 무기를 든 인간형만. 소모성(수류탄 등)·일회성 로켓 발사기는 제외합니다.
        private static bool IsCandidate(Pawn pawn)
        {
            if (pawn.Dead || !pawn.RaceProps.Humanlike || pawn.equipment == null)
            {
                return false;
            }

            ThingWithComps primary = pawn.equipment.Primary;
            if (primary == null || !primary.def.IsRangedWeapon)
            {
                return false;
            }

            ThingDef def = primary.def;
            bool oneUse = def.Verbs.Any(v => v.verbClass != null && v.verbClass.Name.Contains("OneUse"));
            bool consumable = def.thingCategories != null && def.thingCategories.Any(c => c.defName == "Grenades");
            return !oneUse && !consumable;
        }

        private static void ReplaceWeapon(Pawn pawn, List<ThingDef> uniqueWeapons)
        {
            ThingWithComps old = pawn.equipment.Primary;
            // 같은 무기의 특제 버전(예: Gun_Revolver → Gun_Revolver_Unique)이 있으면 그것, 없으면 특제 무기 중 랜덤.
            ThingDef newDef = DefDatabase<ThingDef>.GetNamedSilentFail(old.def.defName + UniqueSuffix);
            if (newDef == null || !uniqueWeapons.Contains(newDef))
            {
                newDef = PickByFactionTech(pawn.Faction, uniqueWeapons);
            }

            pawn.equipment.DestroyEquipment(old);
            ThingWithComps weapon = (ThingWithComps)ThingMaker.MakeThing(newDef, GenStuff.DefaultStuffFor(newDef));
            pawn.equipment.AddEquipment(weapon);
        }

        // 습격 세력 종류에 맞는 특제 무기를 고릅니다(2026-12-20 사용자 결정).
        // 부족민(중세 이하) → 중세 이하 특제 무기(예: 장궁). 해적 등 산업 이상 → 산업~세력 기술 수준의 특제 총기.
        // 맞는 것이 없으면 세력 기술 수준 이하 전체, 그래도 없으면 전체에서 고릅니다.
        private static ThingDef PickByFactionTech(Faction faction, List<ThingDef> uniqueWeapons)
        {
            TechLevel tech = faction?.def.techLevel ?? TechLevel.Industrial;
            IEnumerable<ThingDef> matched = tech <= TechLevel.Medieval
                ? uniqueWeapons.Where(d => d.techLevel <= TechLevel.Medieval)
                : uniqueWeapons.Where(d => d.techLevel >= TechLevel.Industrial && d.techLevel <= tech);

            if (matched.TryRandomElement(out ThingDef result))
            {
                return result;
            }

            if (uniqueWeapons.Where(d => d.techLevel <= tech).TryRandomElement(out result))
            {
                return result;
            }

            return uniqueWeapons.RandomElement();
        }

        private static void InstallDeathAcidifier(Pawn pawn)
        {
            HediffDef acidifier = DefDatabase<HediffDef>.GetNamedSilentFail("DeathAcidifier");
            if (acidifier == null || pawn.health.hediffSet.HasHediff(acidifier))
            {
                return;
            }

            pawn.health.AddHediff(acidifier, pawn.RaceProps.body.corePart);
        }
    }
}
