using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace AnimaPilgrims
{
    public class IncidentWorker_AnimaPilgrims : IncidentWorker
    {
        private const int PemmicanPerPerson = 32; // 0.05 × 32 = 1.6 = 하루치
        private const int PeoplePerCarrier = 4;
        private const float SpareWoodFactor = 1.3f;

        private static readonly (string kind, float weight)[] Kinds =
        {
            ("Tribal_Hunter", 4f), ("Tribal_HeavyArcher", 4f), ("Tribal_Berserker", 2f)
        };

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return parms.target is Map map && base.CanFireNowSub(parms) && ModsConfig.RoyaltyActive
                && PilgrimUtility.FindTree(map) != null && !PilgrimUtility.JobsOn(map).Any();
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (!(parms.target is Map map) || !ModsConfig.RoyaltyActive || PilgrimUtility.JobsOn(map).Any())
            {
                return false;
            }

            Thing tree = PilgrimUtility.FindTree(map);
            if (tree == null)
            {
                return false;
            }

            AnimaPilgrimsSettings settings = AnimaPilgrimsMod.Settings;
            // 기본 인원 + 현재 습격 점수(게임이 습격 규모를 정할 때 쓰는 값)에 비례한 추가 인원.
            int people = settings.people.RandomInRange + Mathf.FloorToInt(StorytellerUtility.DefaultThreatPointsNow(map) / settings.pointsPerExtra);
            people = Mathf.Clamp(people, 1, settings.maxPeople);
            if (!PilgrimHouse.TryFindExisting(map, tree, people, out CellRect house) && !PilgrimHouse.TryFindSite(map, tree, people, out house))
            {
                return false;
            }

            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Neutral, false,
                    c => map.reachability.CanReach(c, house.CenterCell, PathEndMode.OnCell, walk)))
            {
                return false;
            }

            Faction faction = PilgrimUtility.GetFaction();
            PilgrimUtility.SetPlayerRelation(faction, FactionRelationKind.Neutral);

            int stayTicks = Mathf.RoundToInt(Rand.Range((float)settings.stayDays.min, settings.stayDays.max) * GenDate.TicksPerDay);
            LordJob_AnimaPilgrims job = new LordJob_AnimaPilgrims(map, faction, tree, house, people, stayTicks);

            List<Pawn> pilgrims = new List<Pawn>();
            for (int i = 0; i < people; i++)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(Kinds.RandomElementByWeight(k => k.weight).kind);
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                    forceGenerateNewPawn: true, forceAddFreeWarmLayerIfNeeded: true, allowFood: false));
                Thing pemmican = ThingMaker.MakeThing(ThingDefOf.Pemmican);
                pemmican.stackCount = PemmicanPerPerson;
                pawn.inventory.innerContainer.TryAdd(pemmican);
                PilgrimGear.Prepare(pawn);
                pilgrims.Add(pawn);
            }

            List<Pawn> carriers = MakeCarriers(faction, map, job, people);
            List<Pawn> all = pilgrims.Concat(carriers).ToList();
            foreach (Pawn pawn in all)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 5), map, WipeMode.Vanish);
            }

            LordMaker.MakeNewLord(faction, job, map, all);
            SendStandardLetter("AnimaPilgrims_LetterLabel".Translate(),
                "AnimaPilgrims_LetterText".Translate(people, Mathf.RoundToInt(stayTicks / (float)GenDate.TicksPerDay)),
                LetterDefOf.NeutralEvent, parms, pilgrims);
            return true;
        }

        // 머팔로에 집 지을 나무와 침낭을 나눠 싣습니다.
        private static List<Pawn> MakeCarriers(Faction faction, Map map, LordJob_AnimaPilgrims job, int people)
        {
            PawnKindDef muffalo = DefDatabase<PawnKindDef>.GetNamed("Muffalo");
            int count = Mathf.Max(1, Mathf.CeilToInt(people / (float)PeoplePerCarrier));
            List<Pawn> carriers = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                Pawn carrier = PawnGenerator.GeneratePawn(muffalo, faction, map.Tile);
                PilgrimGear.Bless(carrier);
                carriers.Add(carrier);
            }

            int wood = Mathf.CeilToInt(job.plan.Where(p => !p.done).Sum(p => p.WoodCost) * SpareWoodFactor);
            for (int i = 0; wood > 0; i++)
            {
                Thing stack = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                stack.stackCount = Mathf.Min(wood, stack.def.stackLimit);
                wood -= stack.stackCount;
                carriers[i % count].inventory.innerContainer.TryAdd(stack, false);
            }

            ThingDef leather = DefDatabase<ThingDef>.GetNamedSilentFail("Leather_Plain") ?? ThingDefOf.Cloth;
            int newBeds = job.beds.Count(c => c.GetFirstThing(map, ThingDefOf.Bedroll) == null); // 옛 집에 남은 침낭은 다시 씁니다.
            for (int i = 0; i < newBeds; i++)
            {
                Thing bed = ThingMaker.MakeThing(ThingDefOf.Bedroll, leather);
                carriers[i % count].inventory.innerContainer.TryAdd(bed.TryMakeMinified(), false);
            }

            return carriers;
        }
    }
}
