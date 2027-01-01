using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace NomadVillage
{
    [DefOf]
    public static class NomadDefOf
    {
        public static FactionDef NomadVillage_Faction;
        public static LetterDef NomadVillage_RequestLetter;
        public static WorkTypeDef Cooking;
        public static DutyDef NomadVillage_Stay;
        public static DutyDef NomadVillage_Herd;
        public static DutyDef NomadVillage_Exit;
        public static JobDef NomadVillage_Unload;
        public static JobDef NomadVillage_Build;
        public static JobDef NomadVillage_Clean;
        public static JobDef NomadVillage_CutTree;
        public static JobDef NomadVillage_PlaceBed;
        public static JobDef NomadVillage_Pack;
        public static JobDef NomadVillage_TakeCargo;
        public static JobDef NomadVillage_TendHerd;
        public static JobDef NomadVillage_Forage;
        public static JobDef NomadVillage_Hunt;
        public static JobDef NomadVillage_PickUp;
        public static JobDef NomadVillage_Store;
        public static JobDef NomadVillage_Butcher;
        public static JobDef NomadVillage_Cook;
        public static JobDef NomadVillage_Preserve;
        public static JobDef NomadVillage_MakeHay;
        public static JobDef NomadVillage_Tame;
        public static JobDef NomadVillage_Slaughter;
        public static JobDef NomadVillage_Herbs;
        public static JobDef NomadVillage_Herding;
        public static JobDef NomadVillage_Fireside;
        public static JobDef NomadVillage_Care;
        public static JobDef NomadVillage_Rescue;
        public static HediffDef NomadVillage_HerdBond;
        public static HediffDef NomadVillage_WellTended;
        public static TraderKindDef NomadVillage_Trader;
        public static ThingDef NomadVillage_GerWall;
        public static ThingDef Plant_TallGrass;
        public static ThingDef Fence;
        public static ThingDef FenceGate;
        public static ThingDef ShelfSmall;
        public static ThingDef Ambrosia;
        public static ThingDef RawBerries;
        public static ThingDef Plant_Bush;

        static NomadDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(NomadDefOf));
        }
    }

    public static class NomadUtility
    {
        public static LordJob_NomadVillage JobOf(Pawn pawn)
        {
            return pawn.GetLord()?.LordJob as LordJob_NomadVillage;
        }

        public static IEnumerable<LordJob_NomadVillage> JobsOn(Map map)
        {
            return map.lordManager.lords.Select(l => l.LordJob).OfType<LordJob_NomadVillage>();
        }

        public static Faction GetFaction()
        {
            FactionDef def = NomadDefOf.NomadVillage_Faction;
            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                IdeoGenerationParms ideo = ModsConfig.IdeologyActive ? new IdeoGenerationParms(def) : default;
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, ideo, true));
                Find.FactionManager.Add(faction);
            }

            return faction;
        }

        public static void SetPlayerRelation(Faction faction, FactionRelationKind kind)
        {
            Faction player = Faction.OfPlayer;
            if (faction.RelationKindWith(player) == kind)
            {
                return;
            }

            faction.SetRelationDirect(player, kind, false, null, null);
            if (faction.RelationKindWith(player) != kind)
            {
                faction.SetRelation(new FactionRelation(player, kind) { baseGoodwill = kind == FactionRelationKind.Hostile ? -100 : 0 });
                foreach (Map map in Find.Maps)
                {
                    map.attackTargetsCache.Notify_FactionHostilityChanged(faction, player);
                }
            }
        }

        // 쥐, 다람쥐, 토끼처럼 작은 종류. 새끼인지는 보지 않습니다.
        public static bool IsSmall(Pawn animal)
        {
            return animal.RaceProps.baseBodySize < 0.5f;
        }

        // 유독성 낙진이나 독성 분출기의 독이 퍼져 있는지. 둘은 같은 클래스를 씁니다.
        public static bool Poisoned(Map map)
        {
            return map.gameConditionManager.GetActiveCondition<GameCondition_ToxicFallout>() != null;
        }

        // ---- 짐 ----

        public static Thing MakePackedBed()
        {
            ThingDef leather = DefDatabase<ThingDef>.GetNamedSilentFail("Leather_Plain") ?? ThingDefOf.Cloth;
            return ThingMaker.MakeThing(ThingDefOf.Bedroll, leather).TryMakeMinified();
        }

        public static bool IsPackedBed(Thing t)
        {
            return t is MinifiedThing m && m.InnerThing?.def == ThingDefOf.Bedroll;
        }

        // 창고에 모아 둘 물건: 날음식, 건초, 가죽, 털, 은, 암브로시아 등. 각자 쓰는 식사와 약초, 마을 자재(나무·침낭)는 빼고 봅니다.
        public static bool IsGoods(Thing t)
        {
            return t.def != ThingDefOf.WoodLog && !IsPackedBed(t) && t.def != ThingDefOf.MedicineHerbal && (!t.def.IsNutritionGivingIngestible || IsRaw(t) || t.def == ThingDefOf.Hay || t.def == NomadDefOf.Ambrosia);
        }

        // 창고에 두지 않고 지도자가 몸에 지니는 귀중품: 은과 특이한 물건.
        public static bool IsValuable(Thing t)
        {
            return t.def == ThingDefOf.Silver || NomadRare.Fits(t.def);
        }

        // 떠날 때 가축에 싣는 짐.
        public static bool IsCargo(Thing t)
        {
            return IsPackedBed(t) || (IsGoods(t) && !IsValuable(t));
        }

        // 귀중품을 다른 사람에게 넘깁니다. 받을 사람이 없으면 없앱니다.
        public static void HandOverValuables(Pawn from, Pawn to)
        {
            foreach (Thing thing in from.inventory.innerContainer.Where(IsValuable).ToList())
            {
                if (to == null || from.inventory.innerContainer.TryTransferToContainer(thing, to.inventory.innerContainer, thing.stackCount, true) == 0)
                {
                    thing.Destroy();
                }
            }
        }

        // ---- 식량 ----

        // 먹을 수 있는 것 전부(날것 포함, 사람 고기 제외).
        public static bool IsEdible(Pawn pawn, Thing t)
        {
            return t.def.IsNutritionGivingIngestible && !t.def.IsDrug && !(t is Corpse) && t.def.ingestible.sourceDef?.race?.Humanlike != true
                && pawn.WillEat(t);
        }

        // 조리하지 않고 먹는 음식(식사, 페미컨 등).
        public static bool IsReadyFood(Pawn pawn, Thing t)
        {
            return IsEdible(pawn, t) && !IsRaw(t);
        }

        // 모닥불에서 요리할 재료: 날고기, 열매, 채소, 젖, 알.
        public static bool IsRaw(Thing t)
        {
            IngestibleProperties food = t.def.ingestible;
            return food != null && (food.preferability == FoodPreferability.RawBad || food.preferability == FoodPreferability.RawTasty)
                && (food.foodType & (FoodTypeFlags.Meat | FoodTypeFlags.VegetableOrFruit | FoodTypeFlags.AnimalProduct)) != 0;
        }

        // 마을에서 따러 갈 수 있는 거리의 다 익은 야생 열매. 생활 구역과 저장·재배 구역의 것은 세지 않습니다.
        public static IEnumerable<Plant> WildFood(Map map, IntVec3 center)
        {
            return map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant).OfType<Plant>()
                .Where(p => !p.sown && p.HarvestableNow && p.def.plant.harvestedThingDef?.IsNutritionGivingIngestible == true
                    && !p.def.plant.harvestedThingDef.IsDrug && p.Position.InHorDistOf(center, JobGiver_NomadGather.SearchRadius)
                    && !p.Position.Fogged(map) && !map.areaManager.Home[p.Position] && map.zoneManager.ZoneAt(p.Position) == null);
        }

        public static bool IsForageBush(Plant p, float minGrowth)
        {
            return !p.sown && p.def == NomadDefOf.Plant_Bush && p.Growth >= minGrowth;
        }

        public static float Nutrition(Pawn holder, System.Func<Thing, bool> filter)
        {
            return holder.inventory.innerContainer.Where(filter).Sum(t => t.GetStatValue(StatDefOf.Nutrition) * t.stackCount);
        }
    }

    // 마을이 피해야 할 만큼 위험한 적이 맵에 있는지 살피고, 적 반대쪽으로 나갈 길을 찾습니다.
    public static class NomadThreat
    {
        private const float MinAnimalPower = 150f; // 사람·메카노이드가 아닌 적(식인 동물 등)은 합쳐서 이만큼일 때만
        private const float PathClearance = 20f;

        // 정착지나 유목민을 노리는 적. 둥지를 지키는 벌레와 잠든 메카노이드는 세지 않습니다.
        public static List<Pawn> Find(Map map, Faction nomads)
        {
            List<Pawn> threats = new List<Pawn>();
            bool serious = false;
            float animalPower = 0f;
            foreach (Pawn p in map.mapPawns.AllPawnsSpawned)
            {
                if (p.Downed || p.Dead || p.Faction == nomads || p.Faction == Faction.OfPlayer || p.HostFaction != null
                    || (!GenHostility.IsActiveThreatTo(p, Faction.OfPlayer, true, false) && !GenHostility.IsActiveThreatTo(p, nomads, true, false)))
                {
                    continue;
                }

                threats.Add(p);
                if (p.Faction != null && (p.RaceProps.Humanlike || p.RaceProps.IsMechanoid))
                {
                    serious = true;
                }
                else
                {
                    animalPower += p.kindDef.combatPower;
                }
            }

            if (!serious && animalPower < MinAnimalPower)
            {
                threats.Clear();
            }

            return threats;
        }

        // 적에게서 가장 먼 맵 가장자리. 가는 길이 적 가까이를 지나는 곳은 뒤로 미룹니다. 적이 없으면 가장 가까운 곳.
        public static bool TryFindExit(Map map, IntVec3 from, List<Pawn> threats, Pawn walker, out IntVec3 exit)
        {
            exit = IntVec3.Invalid;
            float best = float.MinValue;
            TraverseParms walk = TraverseParms.For(walker, Danger.Deadly);
            int index = 0;
            foreach (IntVec3 c in CellRect.WholeMap(map).EdgeCells)
            {
                if (index++ % 5 != 0 || !c.Standable(map) || c.Fogged(map))
                {
                    continue;
                }

                float distance = c.DistanceTo(from);
                float score = -distance;
                if (threats.Count > 0)
                {
                    score = threats.Min(t => t.Position.DistanceTo(c)) - distance * 0.4f;
                    if (threats.Any(t => DistanceToPath(t.Position, from, c) < PathClearance))
                    {
                        score -= 500f;
                    }
                }

                if (score > best && map.reachability.CanReach(from, c, PathEndMode.OnCell, walk))
                {
                    best = score;
                    exit = c;
                }
            }

            return exit.IsValid;
        }

        private static float DistanceToPath(IntVec3 point, IntVec3 from, IntVec3 to)
        {
            Vector2 a = new Vector2(from.x, from.z);
            Vector2 line = new Vector2(to.x, to.z) - a;
            Vector2 p = new Vector2(point.x, point.z) - a;
            float along = line.sqrMagnitude < 1f ? 0f : Mathf.Clamp01(Vector2.Dot(p, line) / line.sqrMagnitude);
            return (p - line * along).magnitude;
        }
    }
}
