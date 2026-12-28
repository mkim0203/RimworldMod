using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace FrontierRaids
{
    // 습격 23 (2026-12-28 사용자 요청, docs/tasks/RAID23.md): 고통의 기계인간. (Anomaly, Biotech 필요)
    //   고통구체의 기술을 쓰는 인간형 보스가 기지에서 떨어진 야외에 잠든 채 나타남 → 3시간 뒤 외부 세력이 와서 보스를 노림
    //   → 보스가 죽으면 상자를 남기고, 살아 있는 외부 세력이 상자를 들고 후퇴 → 1일이 지나면 보스는 떠남.
    //   진행은 MapComponent_HumanMech.
    public class IncidentWorker_RaidHumanMech : IncidentWorker_FrontierRaid
    {
        private const float MinPoints = 300f;

        // 정착지 건물에서 떨어진 거리. 앞의 거리로 자리가 없으면 다음 거리로 다시 찾습니다.
        private static readonly int[] ColonyDistances = { 65, 50, 35 };
        private const int EdgeMargin = 15;
        private const int TriesPerDistance = 600;

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms) && parms.target is Map map && CanStartOn(map)
                && FindFaction(parms) != null && TryFindSpot(map, out _);
        }

        private static bool CanStartOn(Map map)
        {
            MapComponent_HumanMech comp = map.GetComponent<MapComponent_HumanMech>();
            return ModsConfig.AnomalyActive && ModsConfig.BiotechActive && HumanMechUtility.BossKind != null
                && !map.Biome.inVacuum && comp != null && !comp.Active;
        }

        public override string ManualFailReason(Map map)
        {
            if (map.GetComponent<MapComponent_HumanMech>()?.Active == true)
            {
                return "FrontierRaids_HumanMechFailActive".Translate();
            }

            return map.Biome.inVacuum || !TryFindSpot(map, out _) ? "FrontierRaids_HumanMechFailNoSpot".Translate().ToString() : null;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (!(parms.target is Map map) || !CanStartOn(map))
            {
                return false;
            }

            Faction faction = FindFaction(parms);
            return faction != null && TryFindSpot(map, out IntVec3 spot)
                && map.GetComponent<MapComponent_HumanMech>().Begin(spot, faction, Mathf.Max(parms.points, MinPoints));
        }

        private Faction FindFaction(IncidentParms parms)
        {
            Faction chosen = parms.faction ?? FrontierRaidUtility.forcedFaction;
            if (chosen != null && !chosen.defeated && chosen.def.humanlikeFaction && chosen.HostileTo(Faction.OfPlayer))
            {
                return chosen;
            }

            return FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms);
        }

        private static bool TryFindSpot(Map map, out IntVec3 spot)
        {
            List<IntVec3> buildings = map.listerBuildings.allBuildingsColonist.Select(b => b.Position).ToList();
            CellRect area = CellRect.WholeMap(map).ContractedBy(EdgeMargin);
            foreach (int distance in ColonyDistances)
            {
                for (int i = 0; i < TriesPerDistance; i++)
                {
                    IntVec3 c = area.RandomCell;
                    if (c.Standable(map) && !c.Fogged(map) && !c.Roofed(map)
                        && !buildings.Any(b => b.InHorDistOf(c, distance))
                        && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.NoPassClosedDoors)))
                    {
                        spot = c;
                        return true;
                    }
                }
            }

            spot = IntVec3.Invalid;
            return false;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
        }
    }

    // 보상. 상자: 은·금 / 초월공학 신체 부위 / 고급 장비 중 하나, 가치(은 기준)는 보스의 체력과 같음(2026-12-28 사용자 결정).
    public static class HumanMechLoot
    {

        private const int MaxGear = 8;

        public static List<Thing> CrateContents(float value)
        {
            List<Thing> result;
            switch (Rand.Range(0, 3))
            {
                case 0:
                    result = PirateShipCargo.Metals(value);
                    break;
                case 1:
                    result = PirateShipCargo.BodyParts(value);
                    break;
                default:
                    result = Gear(value);
                    break;
            }

            // 물건으로 못 채운 가치는 은으로 채웁니다.
            float left = value - result.Sum(t => t.MarketValue * t.stackCount);
            if (left >= 1f)
            {
                PirateShipCargo.AddStacks(result, ThingDefOf.Silver, Mathf.FloorToInt(left / ThingDefOf.Silver.BaseMarketValue));
            }

            return result;
        }

        // 고통구체의 원본 전리품과 같은 양.
        public static List<Thing> Drops()
        {
            List<Thing> result = new List<Thing>();
            PirateShipCargo.AddStacks(result, ThingDefOf.Shard, 2);
            PirateShipCargo.AddStacks(result, ThingDefOf.Steel, 200);
            PirateShipCargo.AddStacks(result, ThingDefOf.Plasteel, 100);
            PirateShipCargo.AddStacks(result, ThingDefOf.Bioferrite, 35);
            return result;
        }

        // 우주 기술 이상의 무기·방어구, 품질은 뛰어남~걸작.
        private static List<Thing> Gear(float value)
        {
            List<Thing> result = new List<Thing>();
            float left = value;
            List<ThingDef> defs = DefDatabase<ThingDef>.AllDefs
                .Where(d => (d.IsWeapon || d.IsApparel) && d.techLevel >= TechLevel.Spacer && d.HasComp(typeof(CompQuality))
                    && d.tradeability != Tradeability.None && !d.destroyOnDrop && !d.HasComp(typeof(CompUniqueWeapon))
                    && d.BaseMarketValue >= 300f)
                .ToList();
            for (int i = 0; i < 30 && result.Count < MaxGear; i++)
            {
                if (!defs.Where(d => d.BaseMarketValue <= left).TryRandomElement(out ThingDef def))
                {
                    break;
                }

                Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
                thing.TryGetComp<CompQuality>()?.SetQuality(Rand.Chance(0.25f) ? QualityCategory.Masterwork : QualityCategory.Excellent,
                    ArtGenerationContext.Outsider);
                float price = thing.MarketValue;
                if (price <= left)
                {
                    result.Add(thing);
                    left -= price;
                }
            }

            return result;
        }
    }
}
