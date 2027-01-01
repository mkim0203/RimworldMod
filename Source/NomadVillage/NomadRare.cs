using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace NomadVillage
{
    // 번 돈으로 떠나 있는 동안 사 오는 특이한 물건. 안 팔린 것은 다음에 올 때 다른 종류로 바꿔 옵니다.
    public static class NomadRare
    {
        private const int MaxKinds = 3;
        private const int MaxPerKind = 3;             // 비싼 것은 몇 개만
        private const float CheapPrice = 20f;         // 이보다 싼 것(고급 직물 등)은 여러 개를 한 묶음으로
        private const int CheapLeast = 20;            // 싼 것은 적어도 이만큼. 살 돈이 안 되면 고르지 않습니다.
        private const float SmallShare = 0.1f;        // 가진 돈에 비해 너무 싼 것은 드물게

        private static readonly string[] Tags = { "ExoticMisc", "Artifact" };
        private static HashSet<ThingDef> pool;

        // 게임의 상인이 이국적인 물건으로 파는 것과 책. 무기, 약, 상인이 팔지 않는 물건, 공포 확장팩의 물건은 뺍니다.
        private static HashSet<ThingDef> Pool => pool ?? (pool = DefDatabase<ThingDef>.AllDefs.Where(d => d.category == ThingCategory.Item
            && (d.tradeTags?.Any(Tags.Contains) == true || typeof(Book).IsAssignableFrom(d.thingClass))
            && d.tradeability.TraderCanSell() && !d.IsWeapon && !d.IsMedicine && !d.IsNutritionGivingIngestible && d.BaseMarketValue > 0f
            && !ModContentPack.AnomalyModPackageId.EqualsIgnoreCase(d.modContentPack?.PackageId)).ToHashSet());

        public static bool Fits(ThingDef def)
        {
            return Pool.Contains(def);
        }

        private static int Least(ThingDef def)
        {
            return def.BaseMarketValue < CheapPrice ? Mathf.Min(def.stackLimit, CheapLeast) : 1;
        }

        // budget 안에서 서로 다른 것을 몇 가지 삽니다. 산 값만큼 funds에서 뺍니다.
        public static List<Thing> Buy(float budget, ICollection<ThingDef> unsold, Faction faction, RimWorld.Planet.PlanetTile tile, ref float funds)
        {
            List<Thing> bought = new List<Thing>();
            List<ThingDef> choices = Pool.Where(d => !unsold.Contains(d)).ToList();
            float small = budget * SmallShare;
            while (bought.Count < MaxKinds)
            {
                float left = budget;
                choices.RemoveAll(d => d.BaseMarketValue * Least(d) > left);
                if (!choices.TryRandomElementByWeight(d => d.BaseMarketValue < small ? 0.3f : 1f, out ThingDef def))
                {
                    break;
                }

                choices.Remove(def);
                float price = def.BaseMarketValue;
                int most = Mathf.Min(def.stackLimit, price < CheapPrice ? def.stackLimit : MaxPerKind);
                int count = Mathf.Clamp(Mathf.FloorToInt(budget / (MaxKinds - bought.Count) / price), Least(def), most);
                Thing thing = StockGeneratorUtility.TryMakeForStockSingle(def, count, faction);
                if (thing == null)
                {
                    continue;
                }

                // 게임의 상인 물건처럼 품질을 정합니다. 책은 이때 제목과 설명이 생기며, 없으면 거래 창의 설명에서 오류가 납니다.
                thing.PostGeneratedForTrader(NomadDefOf.NomadVillage_Trader, tile, faction);

                // 품질에 따라 값이 달라지는 것이 있으므로 만든 뒤에 다시 셉니다.
                float cost = thing.MarketValue * thing.stackCount;
                if (cost > budget)
                {
                    thing.Destroy();
                    continue;
                }

                budget -= cost;
                funds -= cost;
                bought.Add(thing);
            }

            return bought;
        }

        // 제목과 설명 없이 만들어졌던 책을 불러올 때 고칩니다. 정착민이 이미 산 책도 포함합니다.
        public static void RepairBooks(IEnumerable<Pawn> members)
        {
            IEnumerable<IThingHolder> holders = Find.Maps.Cast<IThingHolder>().Concat(Find.WorldObjects.Caravans).Concat(members);
            foreach (Book book in holders.SelectMany(h => ThingOwnerUtility.GetAllThingsRecursively(h, false)).OfType<Book>()
                .Where(b => b.Title.NullOrEmpty()).Distinct().ToList())
            {
                book.PostGeneratedForTrader(NomadDefOf.NomadVillage_Trader, RimWorld.Planet.PlanetTile.Invalid, null);
            }
        }
    }

    // 지도자가 특이한 물건을 사고팔 수 있게 합니다. 물건은 여기서 만들지 않습니다.
    public class StockGenerator_NomadRare : StockGenerator
    {
        public override IEnumerable<Thing> GenerateThings(RimWorld.Planet.PlanetTile forTile, Faction faction = null)
        {
            return Enumerable.Empty<Thing>();
        }

        public override bool HandlesThingDef(ThingDef thingDef)
        {
            return NomadRare.Fits(thingDef);
        }
    }
}