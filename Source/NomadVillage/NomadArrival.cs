using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace NomadVillage
{
    // 정착 허락 묻기, 도착, 습격 뒤 돌아오기.
    public static class NomadArrival
    {
        public const int StartPeople = 5;
        private const int StartAnimals = 6;
        public const int MinMilkers = 2;
        private const int PemmicanPerPerson = 32; // 약 하루치
        private const float MinPlantDensity = 0.01f; // 사막은 0.05, 고열사막은 0.002, 빙상과 우주는 0
        private const int RequestTimeout = GenDate.TicksPerDay;
        private const float SpareWoodFactor = 1.3f;
        private const float HearthTemperature = 15f; // 도착할 때 이보다 추우면 집 안 모닥불 몫의 나무도 가져옵니다.

        private static readonly (string kind, float weight)[] Kinds =
        {
            ("Tribal_Archer", 4f), ("Tribal_Warrior", 3f), ("Tribal_Hunter", 2f)
        };

        // 짐을 싣는 가축이 먼저. 말·알파카·머팔로가 가장 흔합니다.
        public static readonly (string kind, float weight)[] PackAnimals =
        {
            ("Horse", 4f), ("Alpaca", 4f), ("Muffalo", 4f), ("Donkey", 2f), ("Dromedary", 2f), ("Yak", 2f), ("Bison", 1f)
        };

        public static readonly (string kind, float weight)[] OtherAnimals =
        {
            ("Goat", 3f), ("Sheep", 3f), ("Cow", 2f)
        };

        // ---- 허락 묻기 ----

        // 지금 올 수 있는 맵이면 바로 들어오거나(ask가 false) 허락을 묻는 편지를 보냅니다.
        public static bool TryRequest(Map map, bool ask)
        {
            GameComponent_NomadVillage game = GameComponent_NomadVillage.Instance;
            if (game.Busy || Find.LetterStack.LettersListForReading.Any(l => l is ChoiceLetter_NomadRequest)
                || NomadThreat.Find(map, NomadUtility.GetFaction()).Count > 0 || !CanSettle(map, out _))
            {
                return false;
            }

            if (!ask)
            {
                if (!TryArrive(map, true))
                {
                    return false;
                }

                game.ScheduleNext();
                return true;
            }

            bool again = game.group.AnyoneLeft;
            ChoiceLetter_NomadRequest letter = (ChoiceLetter_NomadRequest)LetterMaker.MakeLetter("NomadVillage_RequestLabel".Translate(),
                (again ? "NomadVillage_RequestAgainText" : "NomadVillage_RequestText").Translate(), NomadDefOf.NomadVillage_RequestLetter, NomadUtility.GetFaction());
            letter.title = letter.Label;
            letter.map = map;
            letter.StartTimeout(RequestTimeout);
            Find.LetterStack.ReceiveLetter(letter);
            game.ScheduleNext();
            return true;
        }

        public static void RequestWithMessage(Map map, bool ask)
        {
            if (!TryRequest(map, ask))
            {
                Messages.Message("NomadVillage_RequestFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        private static bool CanSettle(Map map, out Village village)
        {
            village = null;
            return HasPlants(map) && !NomadUtility.Poisoned(map) && VillageLayout.TryFind(map, map.GetComponent<MapComponent_NomadVillage>()?.village, out village) && TryFindEntry(map, village, out _)
                && NomadUtility.WildFood(map, village.Plaza.rect.CenterCell).Any(); // 따 먹을 열매가 없으면 와도 금방 떠나야 합니다.
        }

        // 풀과 나무가 거의 자라지 않는 땅에는 오지 않습니다. 겨울에 잠시 시든 것은 세지 않도록 땅의 성질로 판단합니다.
        private static bool HasPlants(Map map)
        {
            return map.Biome.plantDensity * map.TileInfo.PlantDensityFactor >= MinPlantDensity;
        }

        private static bool TryFindEntry(Map map, Village village, out IntVec3 entry)
        {
            IntVec3 yard = VillageLayout.YardOf(village.Plaza);
            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            return RCellFinder.TryFindRandomPawnEntryCell(out entry, map, CellFinder.EdgeRoadChance_Neutral, false,
                c => map.reachability.CanReach(c, yard, PathEndMode.OnCell, walk));
        }

        // ---- 도착 ----

        // letter가 true면 편지로, 아니면(이미 편지로 허락받음) 짧은 문구로 도착을 알립니다.
        public static bool TryArrive(Map map, bool letter)
        {
            GameComponent_NomadVillage game = GameComponent_NomadVillage.Instance;
            MapComponent_NomadVillage place = map.GetComponent<MapComponent_NomadVillage>();
            if (game.Busy || place == null || NomadThreat.Find(map, NomadUtility.GetFaction()).Count > 0 || !CanSettle(map, out Village village) || !TryFindEntry(map, village, out IntVec3 entry))
            {
                return false;
            }

            game.StartVisit();
            Faction faction = NomadUtility.GetFaction();
            NomadUtility.SetPlayerRelation(faction, FactionRelationKind.Neutral);
            List<Pawn> members = game.group.Returning();
            int returning = members.Count(p => p.RaceProps.Humanlike);
            int recruits = NomadGrowth.Recruits(members, returning);
            int target = Mathf.Max(StartPeople, returning) + recruits;
            foreach (Pawn pawn in members)
            {
                Find.WorldPawns.RemovePawn(pawn);
                Refresh(pawn, map, faction);
            }

            int people = members.Count(p => p.RaceProps.Humanlike);
            for (; people < target; people++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(Request(DefDatabase<PawnKindDef>.GetNamed(Kinds.RandomElementByWeight(k => k.weight).kind), faction, map));
                pawn.skills?.GetSkill(SkillDefOf.Medicine).EnsureMinLevelWithMargin(4);
                members.Add(pawn);
            }

            AddMilkers(members, faction, map);
            bool grown = NomadGrowth.Spend(members, recruits, faction, map, out bool rare);
            AddAnimals(members, faction, map);
            foreach (Pawn pawn in members.Where(p => p.RaceProps.Humanlike))
            {
                TopUp(pawn, ThingDefOf.Pemmican, PemmicanPerPerson);
                TopUp(pawn, ThingDefOf.MedicineHerbal, 3);
            }

            place.village = village;
            village.Claim(map, faction);
            LoadMaterials(members, village, map, target);
            int stay = Mathf.RoundToInt(Rand.Range((float)NomadVillageMod.Settings.stayDays.min, NomadVillageMod.Settings.stayDays.max) * GenDate.TicksPerDay);
            Enter(members, map, entry, faction, stay);
            TaggedString text = (grown ? "NomadVillage_ArrivedGrown" : "NomadVillage_Arrived").Translate();
            if (game.Refusing)
            {
                text += " " + "NomadVillage_ArrivedWary".Translate();
            }
            else if (rare)
            {
                text += " " + "NomadVillage_ArrivedRare".Translate();
            }

            if (letter)
            {
                Find.LetterStack.ReceiveLetter("NomadVillage_ArrivedLabel".Translate(), text, LetterDefOf.NeutralEvent, new LookTargets(members), faction);
            }
            else
            {
                Messages.Message(text, new LookTargets(members), MessageTypeDefOf.NeutralEvent);
            }

            return true;
        }

        // 습격을 피했던 무리가 그대로 돌아옵니다. 마을 자리는 그대로이고 못 챙긴 물건도 남아 있습니다.
        public static bool TryComeBack(Map map, int stay)
        {
            Village village = map.GetComponent<MapComponent_NomadVillage>()?.village;
            List<Pawn> members = GameComponent_NomadVillage.Instance.group.Returning();
            if (village == null || members.Count == 0 || !TryFindEntry(map, village, out IntVec3 entry))
            {
                return false;
            }

            Faction faction = NomadUtility.GetFaction();
            foreach (Pawn pawn in members)
            {
                Find.WorldPawns.RemovePawn(pawn);
                pawn.mindState.exitMapAfterTick = -99999;
                if (pawn.Downed)
                {
                    Refresh(pawn, map, faction); // 업혀 나갔던 동료가 맵 가장자리에 쓰러져 있지 않게 합니다.
                }
            }

            AddMilkers(members, faction, map);
            village.Claim(map, faction);
            Enter(members, map, entry, faction, stay);
            Messages.Message("NomadVillage_CameBack".Translate(), new LookTargets(members), MessageTypeDefOf.PositiveEvent);
            return true;
        }

        private static void Enter(List<Pawn> members, Map map, IntVec3 entry, Faction faction, int stay)
        {
            NomadGroup group = GameComponent_NomadVillage.Instance.group;
            foreach (Pawn pawn in members)
            {
                group.Add(pawn);
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 6), map, WipeMode.Vanish);
            }

            LordMaker.MakeNewLord(faction, new LordJob_NomadVillage(faction, stay, members.Count(p => p.RaceProps.Humanlike)), map, members);
        }

        private static PawnGenerationRequest Request(PawnKindDef kind, Faction faction, Map map)
        {
            return new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                forceGenerateNewPawn: true, forceAddFreeWarmLayerIfNeeded: true, allowFood: false);
        }

        // 떠나 있는 동안 상처와 병이 나은 것으로 봅니다. 흉터와 잃은 부위는 남습니다(걷는 데 필요한 다리는 게임이 되돌림). 짐은 그대로 가지고 옵니다.
        private static void Refresh(Pawn pawn, Map map, Faction faction)
        {
            HealthUtility.HealNonPermanentInjuriesAndRestoreLegs(pawn);
            foreach (Hediff hediff in pawn.health.hediffSet.hediffs.ToList())
            {
                if (hediff is Hediff_MissingPart missing)
                {
                    missing.IsFresh = false;
                }
                else if (hediff.def == HediffDefOf.BloodLoss || hediff.def == HediffDefOf.Malnutrition || hediff.def == HediffDefOf.Hypothermia
                    || hediff.def == HediffDefOf.Heatstroke || hediff.def == HediffDefOf.WoundInfection)
                {
                    pawn.health.RemoveHediff(hediff);
                }
            }

            pawn.needs?.SetInitialLevels();
            pawn.mindState.exitMapAfterTick = -99999;
            foreach (Thing food in pawn.inventory.innerContainer.Where(t => t.TryGetComp<CompRottable>() != null && !t.def.IsMedicine && t.def != NomadDefOf.Ambrosia).ToList())
            {
                food.Destroy(); // 길에서 먹었거나 상한 음식
            }

            if (!pawn.RaceProps.Humanlike)
            {
                return;
            }

            PawnGenerationRequest request = Request(pawn.kindDef, faction, map);
            if (pawn.equipment.Primary == null && !pawn.WorkTagIsDisabled(WorkTags.Violent))
            {
                PawnWeaponGenerator.TryGenerateWeaponFor(pawn, request);
            }

            if (map.mapTemperature.OutdoorTemp < pawn.GetStatValue(StatDefOf.ComfyTemperatureMin) - 10f)
            {
                PawnApparelGenerator.GenerateStartingApparelFor(pawn, request);
            }
        }

        private static void TopUp(Pawn pawn, ThingDef def, int count)
        {
            int missing = count - pawn.inventory.innerContainer.TotalStackCountOfDef(def);
            if (missing > 0)
            {
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = missing;
                pawn.inventory.innerContainer.TryAdd(thing);
            }
        }

        // ---- 가축과 짐 ----

        // 모자란 가축을 채웁니다. 지금 기온에 견디는 종류만, 되도록 서로 다른 종류로. 짐을 싣는 가축이 적어도 절반입니다.
        private static void AddAnimals(List<Pawn> members, Faction faction, Map map)
        {
            List<Pawn> animals = members.Where(p => p.RaceProps.Animal).ToList();
            while (animals.Count < StartAnimals)
            {
                bool pack = animals.Count(p => p.RaceProps.packAnimal) * 2 <= animals.Count;
                IEnumerable<(PawnKindDef kind, float weight)> choices = (pack ? PackAnimals : PackAnimals.Concat(OtherAnimals))
                    .Select(a => (DefDatabase<PawnKindDef>.GetNamedSilentFail(a.kind), a.weight)).Where(a => a.Item1 != null);
                Pawn animal = PawnGenerator.GeneratePawn(ChooseKind(choices, animals, map), faction, map.Tile);
                animals.Add(animal);
                members.Add(animal);
            }
        }

        // 지금 기온에 견디는 종류 중에서, 아직 없는 종류를 먼저 고릅니다.
        private static PawnKindDef ChooseKind(IEnumerable<(PawnKindDef kind, float weight)> choices, List<Pawn> animals, Map map)
        {
            float temperature = map.mapTemperature.OutdoorTemp;
            List<(PawnKindDef kind, float weight)> fit = choices.Where(a => temperature >= a.kind.race.GetStatValueAbstract(StatDefOf.ComfyTemperatureMin)
                && temperature <= a.kind.race.GetStatValueAbstract(StatDefOf.ComfyTemperatureMax)).ToList();
            if (fit.Count == 0)
            {
                fit = choices.ToList();
            }

            return fit.RandomElementByWeight(a => animals.Any(p => p.kindDef == a.kind) ? a.weight * 0.15f : a.weight).kind;
        }

        public static bool IsMilker(Pawn pawn)
        {
            CompProperties_Milkable milk = pawn.def.GetCompProperties<CompProperties_Milkable>();
            return milk != null && (!milk.milkFemaleOnly || pawn.gender == Gender.Female) && pawn.ageTracker.CurLifeStage.milkable;
        }

        // 지금 젖이 나오는 가축이 적어도 두 마리가 되게 다 자란 암컷을 더합니다.
        private static void AddMilkers(List<Pawn> members, Faction faction, Map map)
        {
            List<(PawnKindDef kind, float weight)> choices = PackAnimals.Concat(OtherAnimals)
                .Select(a => (kind: DefDatabase<PawnKindDef>.GetNamedSilentFail(a.kind), a.weight))
                .Where(a => a.kind?.race.GetCompProperties<CompProperties_Milkable>() != null && a.kind.race.race.lifeStageAges.Any(l => l.def.milkable)).ToList();
            if (choices.Count == 0)
            {
                return;
            }

            for (int i = members.Count(IsMilker); i < MinMilkers; i++)
            {
                PawnKindDef kind = ChooseKind(choices, members.Where(p => p.RaceProps.Animal).ToList(), map);
                float grown = kind.race.race.lifeStageAges.First(l => l.def.milkable).minAge;
                members.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                    forceGenerateNewPawn: true, fixedBiologicalAge: grown + Rand.Range(0.2f, 3f), fixedGender: Gender.Female)));
            }
        }

        // 아직 없는 건물 몫의 나무와 모자란 침낭을 짐 싣는 가축에 나눠 싣습니다.
        private static void LoadMaterials(List<Pawn> members, Village village, Map map, int people)
        {
            List<Pawn> carriers = members.Where(p => p.RaceProps.packAnimal).ToList();
            if (carriers.Count == 0)
            {
                carriers = members.Where(p => p.RaceProps.Animal).ToList();
            }

            bool cold = map.mapTemperature.OutdoorTemp < HearthTemperature;
            int wood = Mathf.CeilToInt(village.plan.Where(p => !p.done && !p.IsShelf && (!p.winter || cold)).Sum(p => p.WoodCost) * SpareWoodFactor)
                - members.Sum(p => p.inventory.innerContainer.TotalStackCountOfDef(ThingDefOf.WoodLog));
            for (int i = 0; wood > 0; i++)
            {
                Thing stack = ThingMaker.MakeThing(ThingDefOf.WoodLog);
                stack.stackCount = Mathf.Min(wood, stack.def.stackLimit);
                wood -= stack.stackCount;
                carriers[i % carriers.Count].inventory.innerContainer.TryAdd(stack, false);
            }

            int ready = village.beds.Count(c => c.GetFirstThing(map, ThingDefOf.Bedroll) != null)
                + members.Sum(p => p.inventory.innerContainer.Count(NomadUtility.IsPackedBed));
            for (int i = ready; i < people; i++)
            {
                carriers[i % carriers.Count].inventory.innerContainer.TryAdd(NomadUtility.MakePackedBed(), false);
            }
        }
    }

    // 정착을 허락할지 묻는 편지. 하루 안에 답하지 않으면 그냥 지나갑니다.
    public class ChoiceLetter_NomadRequest : ChoiceLetter
    {
        public Map map;

        public override bool CanDismissWithRightClick => false;

        public override bool CanShowInLetterStack => base.CanShowInLetterStack && map != null && Find.Maps.Contains(map);

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }

                yield return new DiaOption("NomadVillage_RequestAccept".Translate())
                {
                    action = () =>
                    {
                        Find.LetterStack.RemoveLetter(this);
                        if (map == null || !Find.Maps.Contains(map) || !NomadArrival.TryArrive(map, false))
                        {
                            Messages.Message("NomadVillage_NoRoom".Translate(), MessageTypeDefOf.NeutralEvent);
                        }
                    },
                    resolveTree = true
                };
                yield return Option_Reject;
                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref map, "map");
        }
    }

    // 떠난 유목민과 가축을 게임이 정리하지 않고 남겨 두게 합니다.
    [HarmonyPatch(typeof(WorldPawns), nameof(WorldPawns.PassToWorld))]
    public static class Patch_WorldPawns_PassToWorld
    {
        public static void Prefix(Pawn pawn, ref PawnDiscardDecideMode discardMode)
        {
            if (discardMode == PawnDiscardDecideMode.Decide && pawn != null && !pawn.Dead && pawn.Faction?.def == NomadDefOf.NomadVillage_Faction
                && GameComponent_NomadVillage.Instance?.group.Has(pawn) == true)
            {
                discardMode = PawnDiscardDecideMode.KeepForever;
            }
        }
    }
}
