using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace SquadOrders
{
    // 여러 명을 선택하고 음식을 우클릭했을 때 "각자 먹기" 메뉴를 추가합니다. 게임이 이 클래스를 자동으로 찾아 등록합니다.
    public class FloatMenuOptionProvider_EatEach : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => true;
        protected override bool RequiresManipulation => true;

        protected override bool AppliesInt(FloatMenuContext context)
        {
            return context.IsMultiselect;
        }

        public override IEnumerable<FloatMenuOption> GetOptions(FloatMenuContext context)
        {
            HashSet<ThingDef> shown = new HashSet<ThingDef>();
            foreach (Thing clicked in context.ClickedThings)
            {
                ThingDef def = clicked.def;
                if (!IsFood(def) || shown.Contains(def) || !IsAvailable(clicked, clicked, context.map))
                {
                    continue;
                }

                List<Pawn> users = context.ValidSelectedPawns.Where(p => CanEat(p, def)).ToList();
                if (users.Count == 0)
                {
                    continue;
                }

                shown.Add(def);
                string label = "SquadOrders_EatEach".Translate(def.label);
                if (users.Any(p => FoodUtility.MoodFromIngesting(p, clicked, def) < 0f))
                {
                    label += " (" + "WarningFoodDisliked".Translate() + ")";
                }

                Map map = context.map;
                yield return new FloatMenuOption(label, () => EatEach(users, def, clicked, map));
            }
        }

        private static bool IsFood(ThingDef def)
        {
            // 술·약물, 시체, 땅에 심긴 식물은 제외합니다.
            return def.category == ThingCategory.Item
                && def.IsNutritionGivingIngestible
                && def.ingestible.showIngestFloatOption
                && !def.IsDrug
                && !def.IsCorpse;
        }

        private static bool CanEat(Pawn pawn, ThingDef def)
        {
            return pawn.needs?.food != null
                && pawn.RaceProps.CanEverEat(def)
                && FoodUtility.FoodIsSuitable(pawn, def)
                && !FoodUtility.InappropriateForTitle(def, pawn, true);
        }

        private static bool IsAvailable(Thing food, Thing clicked, Map map)
        {
            return food.Spawned
                && food.IngestibleNow
                && !food.IsForbidden(Faction.OfPlayer)
                && !food.Position.Fogged(map)
                && (food == clicked || FloatMenuOptionProvider_EquipEach.InSearchArea(food, map))
                && !food.IsBurning();
        }

        // 배가 찰 만큼의 개수. 한 개의 절반도 못 채울 만큼 배가 부르면 0.
        private static int AmountToFill(Pawn pawn, ThingDef def, float nutritionEach)
        {
            if (nutritionEach <= 0f || pawn.needs.food.NutritionWanted < nutritionEach * 0.5f)
            {
                return 0;
            }

            return FoodUtility.WillIngestStackCountOf(pawn, def, nutritionEach);
        }

        private static bool IsEating(Pawn pawn, ThingDef def)
        {
            return pawn.CurJobDef == JobDefOf.Ingest && pawn.CurJob.targetA.Thing?.def == def;
        }

        // 배고픈 정착민부터 가까운 음식을 받습니다. 먹으면 기분이 나빠지는 것은 뒤로 미룹니다.
        private static void EatEach(List<Pawn> users, ThingDef def, Thing clicked, Map map)
        {
            List<Thing> foods = map.listerThings.ThingsOfDef(def).Where(food => IsAvailable(food, clicked, map)).ToList();
            int eating = 0;
            int shortage = 0;
            foreach (Pawn pawn in users
                .Where(p => p.Spawned && p.Map == map && !p.Downed && p.needs?.food != null)
                .OrderBy(p => p.needs.food.CurLevelPercentage))
            {
                if (IsEating(pawn, def))
                {
                    eating++;
                    continue;
                }

                int needed = AmountToFill(pawn, def, FoodUtility.NutritionForEater(pawn, clicked));
                if (needed == 0)
                {
                    continue;
                }

                if (OrderToEat(pawn, def, foods, needed))
                {
                    eating++;
                }
                else
                {
                    shortage++;
                }
            }

            if (shortage > 0)
            {
                Messages.Message("SquadOrders_EatShortage".Translate(def.label, shortage), MessageTypeDefOf.CautionInput, false);
            }
            else if (eating == 0)
            {
                Messages.Message("SquadOrders_EatAllFull".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        // 한 무더기로 충분하면 그것만, 모자라면 여러 무더기를 이어서 먹게 합니다.
        private static bool OrderToEat(Pawn pawn, ThingDef def, List<Thing> foods, int needed)
        {
            List<Thing> piles = foods
                .Where(food => SocialProperness.IsSociallyProper(food, pawn)
                    && FoodUtility.GetMaxAmountToPickup(food, pawn, needed) > 0)
                .OrderBy(food => FoodUtility.MoodFromIngesting(pawn, food, def) < 0f)
                .ThenBy(food => food.Position.DistanceToSquared(pawn.Position))
                .Where(food => pawn.CanReach(food, PathEndMode.ClosestTouch, Danger.Deadly))
                .ToList();

            Thing enough = piles.FirstOrDefault(food => FoodUtility.GetMaxAmountToPickup(food, pawn, needed) >= needed);
            if (enough != null)
            {
                piles = new List<Thing> { enough };
            }

            bool ordered = false;
            foreach (Thing food in piles)
            {
                int count = FoodUtility.GetMaxAmountToPickup(food, pawn, needed);
                if (count <= 0)
                {
                    continue;
                }

                Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
                job.count = count;
                if (!pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc, ordered))
                {
                    continue;
                }

                ordered = true;
                needed -= count;
                if (needed <= 0)
                {
                    break;
                }
            }

            return ordered;
        }
    }
}
