using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace NomadVillage
{
    // 떠나 있는 동안 가져간 가죽과 털 등을 은으로 바꾸고, 그 은으로 사람과 가축을 늘리고 특이한 물건을 사 옵니다.
    public static class NomadGrowth
    {
        private const int MaxPeople = 15;
        private const int MaxRecruits = 3;
        private const int MaxAnimals = 12;
        private const int MaxNewAnimals = 3;
        private const int RecruitCost = 250;
        private const int Reserve = 100;          // 다음 거래에 쓸 은은 남겨 둡니다.
        private const float RecruitShare = 0.5f;  // 나머지는 특이한 물건과 가축 몫
        private const float RareShare = 0.7f;     // 사람을 들이고 남은 은에서 특이한 물건에 쓰는 몫

        private static IEnumerable<Thing> Goods(IEnumerable<Pawn> members)
        {
            return members.SelectMany(p => p.inventory.innerContainer).Where(t => NomadUtility.IsGoods(t) && t.def != ThingDefOf.Silver
                && (!t.def.IsNutritionGivingIngestible || t.def == NomadDefOf.Ambrosia));
        }

        private static int Silver(IEnumerable<Pawn> members)
        {
            return members.Sum(p => p.inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.Silver));
        }

        // 가져간 물건의 가치로 새로 들일 수 있는 사람 수.
        public static int Recruits(List<Pawn> members, int people)
        {
            if (people == 0)
            {
                return 0;
            }

            float funds = Silver(members) + Goods(members).Sum(t => t.MarketValue * t.stackCount);
            return Mathf.Clamp(Mathf.FloorToInt((funds - Reserve) * RecruitShare / RecruitCost), 0, Mathf.Min(MaxRecruits, Mathf.Max(0, MaxPeople - people)));
        }

        // 물건을 팔고 은을 씁니다. 사람은 부르는 쪽에서 이미 들였습니다. 사람이나 가축이 늘었으면 true. rare는 특이한 물건을 사 왔는지.
        public static bool Spend(List<Pawn> members, int recruits, Faction faction, Map map, out bool rare)
        {
            List<Pawn> people = members.Where(p => p.RaceProps.Humanlike).ToList();
            // 지난번에 안 팔린 특이한 물건도 제값에 처분하고, 이번에는 다른 종류로 가져옵니다.
            HashSet<ThingDef> unsold = Goods(members).Select(t => t.def).Where(NomadRare.Fits).ToHashSet();

            float funds = Silver(members);
            foreach (Thing thing in Goods(members).ToList())
            {
                funds += thing.MarketValue * thing.stackCount;
                thing.Destroy();
            }

            foreach (Thing silver in members.SelectMany(p => p.inventory.innerContainer.Where(t => t.def == ThingDefOf.Silver)).ToList())
            {
                silver.Destroy();
            }

            funds -= recruits * RecruitCost;

            List<Thing> goods = people.Count > 0 ? NomadRare.Buy((funds - Reserve) * RareShare, unsold, faction, map.Tile, ref funds) : new List<Thing>();
            foreach (Thing thing in goods)
            {
                people[0].inventory.innerContainer.TryAdd(thing);
            }

            rare = goods.Count > 0;
            int newAnimals = 0;
            while (newAnimals < MaxNewAnimals && members.Count(p => p.RaceProps.Animal) < MaxAnimals && BuyAnimal(members, faction, map, ref funds))
            {
                newAnimals++;
            }

            GiveSilver(people, Mathf.FloorToInt(funds));
            return recruits > 0 || newAnimals > 0;
        }

        private static void GiveSilver(List<Pawn> people, int count)
        {
            while (count > 0 && people.Count > 0)
            {
                Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
                silver.stackCount = Mathf.Min(count, silver.def.stackLimit);
                count -= silver.stackCount;
                people[0].inventory.innerContainer.TryAdd(silver);
            }
        }

        private static bool BuyAnimal(List<Pawn> members, Faction faction, Map map, ref float funds)
        {
            float budget = funds - Reserve;
            float temperature = map.mapTemperature.OutdoorTemp;
            List<PawnKindDef> choices = NomadArrival.PackAnimals.Concat(NomadArrival.OtherAnimals)
                .Select(a => DefDatabase<PawnKindDef>.GetNamedSilentFail(a.kind))
                .Where(k => k != null && k.race.BaseMarketValue <= budget && temperature >= k.race.GetStatValueAbstract(StatDefOf.ComfyTemperatureMin)
                    && temperature <= k.race.GetStatValueAbstract(StatDefOf.ComfyTemperatureMax)).ToList();
            if (choices.Count == 0)
            {
                return false;
            }

            PawnKindDef kind = choices.RandomElementByWeight(k => members.Any(p => p.kindDef == k) ? 1f : 3f);
            members.Add(PawnGenerator.GeneratePawn(kind, faction, map.Tile));
            funds -= kind.race.BaseMarketValue;
            return true;
        }
    }
}