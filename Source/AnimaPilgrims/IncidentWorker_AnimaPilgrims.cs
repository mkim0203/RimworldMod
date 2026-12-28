using System;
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
        private const int PointsPerExtra = 100; // 습격 점수 이만큼마다 1명 추가
        private static readonly IntRange BasePeople = new IntRange(4, 8);

        private static readonly (string kind, float weight)[] Kinds =
        {
            ("Tribal_Hunter", 4f), ("Tribal_HeavyArcher", 4f), ("Tribal_Berserker", 2f)
        };

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return parms.target is Map map && base.CanFireNowSub(parms) && ModsConfig.RoyaltyActive
                && PilgrimUtility.FindTree(map) != null && !PilgrimUtility.AnyVisit;
        }

        // 다른 모드가 이종족을 바꿔 부족민 조건과 맞지 않게 되는 등 만들지 못하면 기본 인간으로 다시 만듭니다.
        private static Pawn Generate(PawnGenerationRequest request)
        {
            try
            {
                return PawnGenerator.GeneratePawn(request);
            }
            catch (Exception) when (request.ForcedXenotype != null)
            {
                request.ForcedXenotype = XenotypeDefOf.Baseliner;
                return PawnGenerator.GeneratePawn(request);
            }
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (!(parms.target is Map map) || !ModsConfig.RoyaltyActive || PilgrimUtility.AnyVisit)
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
            int people = BasePeople.RandomInRange + Mathf.FloorToInt(StorytellerUtility.DefaultThreatPointsNow(map) / PointsPerExtra);
            people = Mathf.Clamp(people, 1, PilgrimHouse.MaxPeople);
            if (!PilgrimHouse.TryFindRemembered(map, tree, people, out CellRect house, out CellRect oldHouse)
                && !PilgrimHouse.TryFindExisting(map, tree, people, out house, out oldHouse))
            {
                if (!PilgrimHouse.TryFindSite(map, tree, people, out house))
                {
                    return false;
                }

                oldHouse = house;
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
            LordJob_AnimaPilgrims job = new LordJob_AnimaPilgrims(map, faction, tree, house, oldHouse, people, stayTicks);

            // 지난번에 살아서 떠난 사람이 먼저 돌아오고, 모자란 자리는 새 순례자로 채웁니다.
            PilgrimStory story = PilgrimStory.Current;
            List<Pawn> returning = story.StartVisit(people);
            List<Pawn> pilgrims = new List<Pawn>();
            for (int i = 0; i < people; i++)
            {
                Pawn pawn = i < returning.Count ? returning[i] : null;
                XenotypeDef xenotype = pawn == null ? PilgrimUtility.RandomXenotype() : null;
                PawnKindDef kind = pawn?.kindDef ?? (PilgrimUtility.Pacifist(xenotype) ? PilgrimDefOf.AnimaPilgrims_Pacifist
                    : DefDatabase<PawnKindDef>.GetNamed(Kinds.RandomElementByWeight(k => k.weight).kind));
                PawnGenerationRequest request = new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                    forceGenerateNewPawn: true, forceAddFreeWarmLayerIfNeeded: true, allowFood: false,
                    forcedXenotype: xenotype);
                if (pawn == null)
                {
                    pawn = Generate(request);
                }
                else
                {
                    Find.WorldPawns.RemovePawn(pawn);
                    PilgrimGear.Refresh(pawn, request);
                    if (map.mapTemperature.OutdoorTemp < pawn.GetStatValue(StatDefOf.ComfyTemperatureMin) - 10f)
                    {
                        PawnApparelGenerator.GenerateStartingApparelFor(pawn, request); // 지난번 옷으로는 얼어 죽을 추위
                    }
                }

                Thing pemmican = ThingMaker.MakeThing(ThingDefOf.Pemmican);
                pemmican.stackCount = PemmicanPerPerson;
                pawn.inventory.innerContainer.TryAdd(pemmican);
                PilgrimGear.Prepare(pawn);
                pilgrims.Add(pawn);
            }

            bool newElder = story.Join(pilgrims);
            PilgrimGear.DressGroup(pilgrims, story.Elder, map.mapTemperature.OutdoorTemp);
            List<Pawn> carriers = MakeCarriers(faction, map, job, people);
            List<Pawn> all = pilgrims.Concat(carriers).ToList();
            foreach (Pawn pawn in all)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 5), map, WipeMode.Vanish);
            }

            LordMaker.MakeNewLord(faction, job, map, all);
            Current.Game.GetComponent<GameComponent_AnimaPilgrims>().Notify_Visited();
            int days = Mathf.RoundToInt(stayTicks / (float)GenDate.TicksPerDay);
            TaggedString text = returning.Count == 0 ? "AnimaPilgrims_LetterText".Translate(people, days)
                : "AnimaPilgrims_ReturnText".Translate(people, days, returning.Count);
            if (returning.Count > 0)
            {
                text += "\n\n" + (newElder ? "AnimaPilgrims_ReturnNewElder" : "AnimaPilgrims_ReturnElder").Translate(story.Elder.LabelShort);
            }

            SendStandardLetter("AnimaPilgrims_LetterLabel".Translate(), text, LetterDefOf.NeutralEvent, parms, pilgrims);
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

            int newBeds = job.beds.Count(c => c.GetFirstThing(map, ThingDefOf.Bedroll) == null); // 옛 집에 남은 침낭은 다시 씁니다.
            for (int i = 0; i < newBeds; i++)
            {
                carriers[i % count].inventory.innerContainer.TryAdd(PilgrimUtility.MakePackedBed(), false);
            }

            return carriers;
        }
    }
}
