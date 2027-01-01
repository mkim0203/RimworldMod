// 스포일러 주의: 2년 차와 3년 차 이야기.
using System.Collections.Generic;
using System.Linq;
using AnimaPilgrims;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace UntilIReturn
{
    // 상자를 둘러싼 첫 이야기가 어떻게 끝났는지.
    public enum Route
    {
        None,
        Home,
        Away,
        Tree,
        Broken
    }

    public enum Lesson
    {
        Penitent,
        Fugitive,
        Copy,
        Envoy,
        Branch // 갈래마다 다른 사건(StoryBranches.cs)
    }

    public enum Act
    {
        None,
        Waiting,
        Lesson,
        Omen,
        Returned, // 아이가 손님으로 와 있음
        Hostile,  // 아이가 습격대와 함께 옴
        Choice,
        Farewell  // 나무까지 걸어가는 중
    }

    public enum FinalChoice
    {
        Stay,
        Tree,
        Free
    }

    public partial class Story
    {
        private const int HideTicks = Day * 3;
        private const int PulseTicks = 600;
        private const float PulseRadius = 30f;

        public Act act = Act.None;
        public Route route = Route.None;
        public bool copyGenuine;
        public bool envoyHonest;
        public Pawn child;

        private int score;
        private bool opened;
        private bool watchHinted;
        private bool truce;
        private bool rescued;
        private bool spoke;
        private bool hiding;
        private bool secondWave;
        private List<Lesson> lessons = new List<Lesson>();
        private Lesson lesson;
        private Thing copy;
        private int lateTick = -1;     // 다음 일이 일어날 때
        private int lateStart = -1;    // 지금 일이 시작된 때
        private int lateRaidTick = -1;

        public bool Kind => score >= 1;

        private string NatureKey => Kind ? "Kind" : "Cruel";

        // 첫 이야기가 끝나면 부릅니다.
        private void BeginYears(Route result, int firstDelayDays)
        {
            route = result;
            score = result == Route.Home ? 1 : result == Route.Broken ? -1 : 0;
            // 참회자가 상자를 흉내 낸 물건을 알려 주므로 항상 먼저 옵니다.
            lessons = new List<Lesson> { Lesson.Fugitive, Lesson.Copy, Lesson.Envoy }.InRandomOrder().ToList();
            lessons.Insert(0, Lesson.Penitent);
            PlanBranch();
            traced = false;
            traceTick = Now + Mathf.RoundToInt(firstDelayDays * Day * 0.4f);
            opened = watchHinted = truce = secondWave = false;
            act = Act.Waiting;
            lateTick = Now + firstDelayDays * Day;
            lateRaidTick = -1;
        }

        private void ResetYears()
        {
            ResetBranches();
            act = Act.None;
            route = Route.None;
            child = null;
            copy = null;
            lessons = new List<Lesson>();
            score = 0;
            lateTick = lateStart = lateRaidTick = -1;
            rescued = spoke = hiding = truce = secondWave = opened = watchHinted = false;
        }

        private Map StoryMap()
        {
            Map map = box?.MapHeld;
            if (map != null && map.IsPlayerHome)
            {
                return map;
            }

            return Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0)
                .OrderByDescending(m => m.mapPawns.FreeColonistsSpawnedCount).FirstOrDefault();
        }

        private void YearsTick(int now)
        {
            Map map = StoryMap();
            if (map == null)
            {
                return;
            }

            if (lateRaidTick > 0 && now >= lateRaidTick && act == Act.Lesson)
            {
                lateRaidTick = -1;
                FireRaid(map, 0.85f);
            }

            if (act == Act.Waiting || act == Act.Omen)
            {
                NewsTick(map, now);
            }

            switch (act)
            {
                case Act.Farewell:
                    FarewellTick(now);
                    break;
                case Act.Waiting:
                    if (!opened && now >= lateTick - 4 * Day)
                    {
                        opened = true;
                        Send("Year2" + route, LetterDefOf.NeutralEvent, route == Route.Home && box != null ? new LookTargets(box) : LookTargets.Invalid);
                    }

                    TraceTick(map, now);
                    WatchHintTick(map, now);
                    if (now >= lateTick && now % 600 == 0 && Ready(map, lateTick, now))
                    {
                        NextLesson(map, now);
                    }

                    break;
                case Act.Lesson:
                    LessonTick(now);
                    break;
                case Act.Omen:
                    WatchHintTick(map, now);
                    if (now >= lateTick && now % 600 == 0 && Ready(map, lateTick, now))
                    {
                        ReturnChild(map, now);
                    }

                    break;
                case Act.Returned:
                    ReturnedTick(now);
                    break;
                case Act.Hostile:
                    HostileTick(now);
                    break;
                case Act.Choice:
                    ChoiceTick(now);
                    break;
            }
        }

        // 순례자 장로가 와 있으면 누가 보고 있는지 일러 줍니다.
        private void WatchHintTick(Map map, int now)
        {
            if (watchHinted || now % 2400 != 0)
            {
                return;
            }

            Pawn elder = PilgrimStory.Current?.Elder;
            if (elder != null && elder.Spawned && elder.Map == map && !elder.Downed && elder.Awake() && PilgrimUtility.JobOf(elder) != null
                && !elder.Position.OnEdge(map) && Rand.Chance(0.15f))
            {
                watchHinted = true;
                Find.LetterStack.ReceiveLetter("UntilIReturn_ElderLabel".Translate(elder.LabelShort), "UntilIReturn_ElderWatch".Translate(),
                    LetterDefOf.NeutralEvent, elder);
            }
        }

        // ---- 네 번의 시험. 아이는 정착지가 하는 일을 보고 배웁니다. ----

        private void NextLesson(Map map, int now)
        {
            if (lessons.Count == 0)
            {
                act = Act.Omen;
                lateTick = now + Rand.Range(8 * Day, 11 * Day);
                GameConditionDef aurora = DefDatabase<GameConditionDef>.GetNamed("Aurora");
                if (!map.gameConditionManager.ConditionIsActive(aurora))
                {
                    map.gameConditionManager.RegisterCondition(GameConditionMaker.MakeCondition(aurora, Day));
                }

                Send("Omen", LetterDefOf.NeutralEvent, LookTargets.Invalid);
                return;
            }

            if (!StartLesson(lessons[0], map))
            {
                lateTick = now + 2500;
                return;
            }

            lesson = lessons[0];
            lessons.RemoveAt(0);
            act = Act.Lesson;
            lateStart = now;
            hiding = false;
            // 중반의 긴장: 갈래 사건 도중 상자를 찾는 무리가 한 번 들이닥칩니다.
            lateRaidTick = lesson == Lesson.Branch && branchRoute != Route.Broken ? now + Rand.Range(2 * Day, 5 * Day / 2) : -1;
        }

        private bool StartLesson(Lesson next, Map map)
        {
            Faction travelers = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers);
            StrangerMaker.SetRelation(travelers, FactionRelationKind.Neutral);
            Pawn pawn;
            switch (next)
            {
                case Lesson.Branch:
                    return StartBranch(map);

                case Lesson.Penitent:
                    Faction wounded = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Wounded);
                    StrangerMaker.SetRelation(wounded, FactionRelationKind.Neutral);
                    pawn = StrangerMaker.Generate("Tribal_Hunter", PilgrimUtility.GetFaction(), wounded, map);
                    if (!StartScene(Scene.Penitent, pawn, map))
                    {
                        return false;
                    }

                    stranger = pawn;
                    rescued = spoke = false;
                    return true;

                case Lesson.Fugitive:
                    pawn = StrangerMaker.Generate("Villager", null, travelers, map);
                    StrangerMaker.DressWell(pawn, true);
                    offer = Mathf.RoundToInt(Mathf.Clamp(StorytellerUtility.DefaultThreatPointsNow(map) * 1.2f, 600f, 2200f) / 50f) * 50;
                    foreach (Thing silver in Silver(offer))
                    {
                        pawn.inventory.innerContainer.TryAdd(silver); // 장비 탭에서 미리 볼 수 있습니다.
                    }

                    return Visit(pawn, Role.Fugitive, map);

                case Lesson.Copy:
                    copyGenuine = Rand.Chance(0.4f);
                    pawn = StrangerMaker.Generate("Tribal_Hunter", PilgrimUtility.GetFaction(), travelers, map);
                    copy = ThingMaker.MakeThing(StoryDefOf.UntilIReturn_Copy);
                    pawn.inventory.innerContainer.TryAdd(copy);
                    return Visit(pawn, Role.Bearer, map);

                default:
                    Faction wolves = Collectors();
                    if (wolves == null)
                    {
                        lessons.RemoveAt(0); // 적대 세력이 없으면 건너뜁니다.
                        return false;
                    }

                    envoyHonest = Rand.Bool;
                    pawn = StrangerMaker.Generate("Drifter", wolves.def.defName.Contains("Pirate") ? wolves : null, travelers, map);
                    pawn.equipment?.DestroyAllEquipment();
                    if (!envoyHonest)
                    {
                        pawn.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Weapon_GrenadeFrag")));
                    }

                    return Visit(pawn, Role.Envoy, map, wolves.Name);
            }
        }

        private static bool Place(Pawn pawn, Map map, out IntVec3 entry, out IntVec3 spot)
        {
            spot = IntVec3.Invalid;
            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                    map, CellFinder.EdgeRoadChance_Neutral, out entry))
            {
                return false;
            }

            GenSpawn.Spawn(pawn, entry, map);
            if (!RCellFinder.TryFindRandomSpotJustOutsideColony(pawn, out spot))
            {
                spot = entry;
            }

            return true;
        }

        private bool Visit(Pawn pawn, Role role, Map map, string arg = "")
        {
            if (!Place(pawn, map, out IntVec3 entry, out IntVec3 spot))
            {
                return false;
            }

            LordMaker.MakeNewLord(pawn.Faction, new LordJob_Stranger(role, spot, entry), map, new List<Pawn> { pawn });
            stranger = pawn;
            Send(role.ToString(), LetterDefOf.NeutralEvent, pawn, pawn.LabelShort, arg);
            return true;
        }

        private static IEnumerable<Thing> Silver(int amount)
        {
            while (amount > 0)
            {
                Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
                silver.stackCount = Mathf.Min(amount, silver.def.stackLimit);
                amount -= silver.stackCount;
                yield return silver;
            }
        }

        // 지붕 아래 안전한 자리.
        private static IntVec3 Shelter(Map map)
        {
            IntVec3 fallback = map.mapPawns.FreeColonistsSpawned.RandomElementWithFallback()?.Position ?? map.Center;
            return map.areaManager.Home.ActiveCells.Where(c => c.Standable(map) && c.Roofed(map) && c.GetRoom(map)?.IsPrisonCell == false
                && c.GetTemperature(map) > 5f && c.GetTemperature(map) < 35f && map.reachability.CanReachColony(c)).RandomElementWithFallback(fallback);
        }

        private static bool OffMap(Pawn pawn)
        {
            return pawn == null || pawn.Destroyed && !pawn.Dead || !pawn.Dead && pawn.MapHeld == null;
        }

        private void LessonTick(int now)
        {
            // 대답을 듣지 못한 채 쓰러지거나 붙잡힌 사람 때문에 이야기가 멈추지 않게 합니다.
            if (!hiding && lesson != Lesson.Penitent && lesson != Lesson.Branch && now - lateStart > 6 * Day)
            {
                Judge(0);
                return;
            }

            switch (lesson)
            {
                case Lesson.Penitent:
                    PenitentTick(now);
                    break;
                case Lesson.Fugitive:
                    FugitiveTick(now);
                    break;
                case Lesson.Branch:
                    BranchTick(now);
                    break;
                case Lesson.Copy:
                    CopyTick(now);
                    break;
                case Lesson.Envoy:
                    // 대답(LateAnswer)이나 공격으로 끝납니다. 이유 없이 사라졌으면 넘어갑니다.
                    if (stranger == null || stranger.Dead || OffMap(stranger) || stranger.Downed)
                    {
                        Judge(0);
                    }

                    break;
            }
        }

        private void PenitentTick(int now)
        {
            if (scene == Scene.Penitent)
            {
                return; // 아직 걸어오는 중
            }

            Pawn pawn = stranger;
            if (pawn == null || pawn.Dead)
            {
                Judge(-1);
                return;
            }

            if (pawn.Faction == Faction.OfPlayer)
            {
                Judge(1);
                return;
            }

            if (OffMap(pawn))
            {
                Judge(rescued ? 1 : -1);
                return;
            }

            bool prisoner = pawn.guest?.IsPrisoner == true;
            rescued |= pawn.InBed() && pawn.HostFaction == Faction.OfPlayer && !prisoner;
            if (!spoke && pawn.Awake() && (rescued || prisoner) && pawn.health.hediffSet.BleedRateTotal < 0.05f
                && pawn.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) >= 0.3f)
            {
                spoke = true;
                Send("PenitentWords", LetterDefOf.NeutralEvent, pawn, pawn.LabelShort);
            }

            if (now - lateStart > 7 * Day)
            {
                Judge(rescued ? 1 : prisoner ? 0 : -1);
            }
        }

        private void FugitiveTick(int now)
        {
            Pawn pawn = stranger;
            if (!hiding)
            {
                if (pawn == null || pawn.Dead || OffMap(pawn))
                {
                    Judge(pawn == null || !pawn.Dead ? 0 : -1); // 거절은 LateAnswer가 처리합니다.
                }

                return;
            }

            if (pawn == null || pawn.Dead)
            {
                Send("FugitiveDead", LetterDefOf.NegativeEvent, LookTargets.Invalid, pawn?.LabelShort ?? "");
                Judge(0);
                return;
            }

            if (OffMap(pawn))
            {
                // 다쳐서 치료받은 뒤 혼자 떠난 경우에도 값은 치릅니다.
                Map home = StoryMap();
                if (home != null)
                {
                    Thing purse = ThingMaker.MakeThing(ThingDefOf.Silver);
                    purse.stackCount = Mathf.Min(offer, purse.def.stackLimit);
                    SendPorter(home, purse, "FugitivePaid");
                }

                Judge(1);
                return;
            }

            if (pawn.Spawned && !pawn.Downed && JobOf(pawn) == null && pawn.Faction != Faction.OfPlayer && pawn.guest?.IsPrisoner != true
                && !pawn.InMentalState && !HealthAIUtility.ShouldSeekMedicalRest(pawn))
            {
                // 쓰러졌다가 나은 손님이 저절로 떠나지 않게 다시 머물게 합니다.
                pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord);
                Lord stay = LordMaker.MakeNewLord(pawn.Faction, new LordJob_Stranger(Role.Fugitive, Shelter(pawn.Map), pawn.Position), pawn.Map, new List<Pawn> { pawn });
                stay.ReceiveMemo(LordJob_Stranger.HideMemo);
            }

            if (now - lateStart > 12 * Day)
            {
                Judge(1); // 오래 누워 있는 손님 때문에 멈추지 않게 합니다.
                return;
            }

            if (now - lateStart < HideTicks || !Ready(pawn.MapHeld, lateStart + HideTicks, now) || pawn.Downed || !pawn.Spawned)
            {
                return;
            }

            foreach (Thing carried in pawn.inventory.innerContainer.Where(t => t.def == ThingDefOf.Silver).ToList())
            {
                carried.Destroy();
            }

            List<Thing> paid = new List<Thing>();
            foreach (Thing silver in Silver(offer))
            {
                GenPlace.TryPlaceThing(silver, pawn.Position, pawn.Map, ThingPlaceMode.Near, out Thing placed);
                placed?.SetForbidden(false, false);
                paid.Add(placed ?? silver);
            }

            Send("FugitiveThanks", LetterDefOf.PositiveEvent, new LookTargets(paid), pawn.LabelShort, offer.ToString());
            pawn.GetLord()?.ReceiveMemo(LordJob_Stranger.LeaveMemo);
            Judge(1);
        }

        private void CopyTick(int now)
        {
            if (!hiding)
            {
                // 아직 건네받지 않음. 사람이 사라지거나 쓰러지면 그대로 끝.
                if (stranger == null || stranger.Dead || OffMap(stranger))
                {
                    Judge(0);
                }

                return;
            }

            if (copy == null || copy.Destroyed)
            {
                Judge(0);
                return;
            }

            if (copyGenuine)
            {
                if (now - lateStart > 8 * Day && copy.Spawned)
                {
                    Map map = copy.Map;
                    IntVec3 at = copy.Position;
                    copy.Destroy();
                    Thing gold = ThingMaker.MakeThing(ThingDefOf.Gold);
                    gold.stackCount = 90;
                    GenPlace.TryPlaceThing(gold, at, map, ThingPlaceMode.Near);
                    Send("CopyGiftSelf", LetterDefOf.PositiveEvent, gold);
                    Judge(1);
                }
                else if (now - lateStart > 12 * Day)
                {
                    Judge(1); // 상자가 정착지 밖에 있으면 기다리지 않습니다.
                }

                return;
            }

            if (now - lateStart > Day * 3 / 2)
            {
                BlowCopy();
            }
        }

        private void BlowCopy()
        {
            Map map = copy.MapHeld;
            IntVec3 at = copy.PositionHeld;
            bool harm = map != null && map.IsPlayerHome && map.areaManager.Home[at];
            copy.Destroy();
            copy = null;
            if (map != null)
            {
                GenExplosion.DoExplosion(at, map, 6.9f, DamageDefOf.Bomb, null);
                Send("CopyBlown", LetterDefOf.NegativeEvent, new TargetInfo(at, map));
            }

            Judge(harm ? -1 : 1);
        }

        public bool IsCopy(Thing thing)
        {
            return thing == copy && act == Act.Lesson && hiding;
        }

        // 정착민이 모조 상자를 열어 봄. 손재주나 지식이 있으면 터지지 않게 분해합니다.
        public void OpenCopy(Pawn opener)
        {
            if (!IsCopy(copy) || !copy.Spawned)
            {
                return;
            }

            Map map = copy.Map;
            IntVec3 at = copy.Position;
            if (!copyGenuine)
            {
                int skill = Mathf.Max(opener.skills.GetSkill(SkillDefOf.Crafting).Level, opener.skills.GetSkill(SkillDefOf.Intellectual).Level);
                if (skill < 8)
                {
                    BlowCopy();
                    return;
                }
            }

            copy.Destroy();
            copy = null;
            Thing found = ThingMaker.MakeThing(copyGenuine ? ThingDefOf.Gold : ThingDefOf.ComponentIndustrial);
            found.stackCount = copyGenuine ? 90 : 8;
            GenPlace.TryPlaceThing(found, at, map, ThingPlaceMode.Near);
            Send(copyGenuine ? "CopyGift" : "CopyDefused", LetterDefOf.PositiveEvent, found, opener.LabelShort);
            Judge(1);
        }

        // 대화에서 고른 답.
        public void LateAnswer(Pawn pawn, bool accept)
        {
            LordJob_Stranger job = JobOf(pawn);
            if (job == null || act != Act.Lesson || pawn != stranger)
            {
                return;
            }

            Lord lord = job.lord;
            if (job.role == Role.Fugitive)
            {
                if (accept)
                {
                    hiding = true;
                    lateStart = Now;
                    lateRaidTick = Now + Rand.Range(Day / 2, Day);
                    job.spot = Shelter(pawn.Map);
                    lord.ReceiveMemo(LordJob_Stranger.HideMemo);
                    return;
                }

                lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
                Send("FugitiveFound", LetterDefOf.NegativeEvent, LookTargets.Invalid, pawn.LabelShort);
                Judge(-1);
            }
            else if (job.role == Role.Bearer)
            {
                if (accept)
                {
                    hiding = true;
                    lateStart = Now;
                    copy.holdingOwner?.TryDrop(copy, pawn.Position, pawn.Map, ThingPlaceMode.Near, out Thing _);
                    copy.SetForbidden(false, false);
                    lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
                    return;
                }

                lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
                Judge(copyGenuine ? 0 : 1);
            }
            else if (job.role == Role.Envoy)
            {
                lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
                if (accept && envoyHonest)
                {
                    truce = true;
                }

                if (accept && !envoyHonest)
                {
                    // 방심한 밤을 노립니다. 시험이 끝난 뒤에 오므로 일반 습격 예약을 씁니다.
                    ambushTick = Now + Rand.Range(Day / 3, Day * 2 / 3);
                }

                Judge(accept == envoyHonest ? 1 : accept ? 0 : -1);
            }
        }

        private int ambushTick = -1;

        private void AmbushTick(int now)
        {
            if (ambushTick > 0 && now >= ambushTick)
            {
                ambushTick = -1;
                Map map = StoryMap();
                if (map != null)
                {
                    FireRaid(map, 1f);
                    Send("Ambush", LetterDefOf.ThreatBig, LookTargets.Invalid);
                }
            }
        }

        public void LateAttacked(Role role)
        {
            if (act != Act.Lesson)
            {
                return;
            }

            if (role == Role.Fugitive || role == Role.Envoy && envoyHonest)
            {
                Judge(-1);
            }
            else if (role == Role.Envoy)
            {
                Judge(0);
            }
            else if (role == Role.Bearer && !hiding)
            {
                Judge(copyGenuine ? -1 : 0);
            }
        }

        // 아이가 본 것. 좋은 밤이나 나쁜 밤, 그리고 작은 선물로만 드러납니다.
        private void Judge(int delta)
        {
            score += delta;
            act = Act.Waiting;
            lateRaidTick = -1;
            hiding = false;
            copy = null;
            lateTick = Now + Rand.Range(10 * Day, 14 * Day);
            Map map = StoryMap();
            if (delta == 0 || map == null)
            {
                return;
            }

            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned.ToList())
            {
                pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(delta > 0 ? StoryDefOf.UntilIReturn_GoodDream : StoryDefOf.UntilIReturn_BadDream);
            }

            Messages.Message((delta > 0 ? "UntilIReturn_EchoGood" : "UntilIReturn_EchoBad").Translate(), MessageTypeDefOf.SilentInput, false);
            if (delta > 0)
            {
                Thing gift = ThingMaker.MakeThing(ThingDefOf.MedicineHerbal);
                gift.stackCount = 12;
                SendPorter(map, gift, LordJob_WalkIn.Silent);
            }
        }

        // ---- 3년 차: 돌아온 아이 ----

        private Pawn MakeChild(Faction faction, Map map)
        {
            Pawn pawn = StrangerMaker.Generate("Villager", StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers), faction, map);
            pawn.equipment?.DestroyAllEquipment();
            pawn.health.RestorePart(pawn.RaceProps.body.corePart);
            pawn.ageTracker.AgeBiologicalTicks = 18L * GenDate.TicksPerYear;
            pawn.ageTracker.AgeChronologicalTicks = 3L * GenDate.TicksPerYear;
            pawn.Name = new NameSingle(("UntilIReturn_ChildName_" + cry).Translate());
            pawn.story.HairColor = Color.white;
            TraitSet traits = pawn.story.traits;
            foreach (Trait old in traits.allTraits.ToList())
            {
                traits.RemoveTrait(old);
            }

            traits.GainTrait(new Trait(DefDatabase<TraitDef>.GetNamed(Kind ? "Kind" : "Psychopath"), 0, true));
            traits.GainTrait(new Trait(DefDatabase<TraitDef>.GetNamed("GreatMemory"), 0, true));
            pawn.health.AddHediff(StoryDefOf.UntilIReturn_Unfinished);
            return pawn;
        }

        private void ReturnChild(Map map, int now)
        {
            if (route == Route.Home && box != null && box.MapHeld != map)
            {
                lateTick = now + 2500; // 상자가 정착지로 돌아올 때까지 기다립니다.
                return;
            }

            if (route == Route.Broken && !Kind && ReturnHostile(map, now))
            {
                return;
            }

            Faction travelers = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers);
            StrangerMaker.SetRelation(travelers, FactionRelationKind.Neutral);
            child = MakeChild(travelers, map);
            Thing tree = PilgrimUtility.FindTree(map);
            IntVec3 at;
            if (route == Route.Home && box != null && box.MapHeld == map)
            {
                at = box.PositionHeld;
                box.Destroy();
                box = null;
            }
            else if (route == Route.Tree && tree != null)
            {
                at = tree.Position;
            }
            else if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                map, CellFinder.EdgeRoadChance_Neutral, out at))
            {
                lateTick = now + 2500;
                child = null;
                return;
            }

            phase = Phase.Growing;
            GenSpawn.Spawn(child, CellFinder.RandomClosewalkCellNear(at, map, 2), map);
            if (route == Route.Home || route == Route.Tree)
            {
                FleckMaker.Static(at, map, FleckDefOf.PsycastAreaEffect, 6f);
            }

            List<Pawn> party = new List<Pawn> { child };
            if (route == Route.Away && owner != null && !owner.Dead && !owner.Discarded && owner.IsWorldPawn() && owner.Faction == travelers)
            {
                Find.WorldPawns.RemovePawn(owner);
                GenSpawn.Spawn(owner, CellFinder.RandomClosewalkCellNear(at, map, 3), map);
                party.Add(owner);
            }

            LordMaker.MakeNewLord(travelers, new LordJob_Stranger(Role.Child, Shelter(map), at), map, party);
            stranger = child;
            act = Act.Returned;
            lateStart = now;
            lateTick = now + Day * 3 / 2;
            secondWave = false;
            Send("Return" + route, LetterDefOf.PositiveEvent, child, child.LabelShort);
            if (AnimaPilgrimsMod.Settings.enabled && !PilgrimUtility.AnyVisit && tree != null)
            {
                PilgrimUtility.TryFire(map);
            }
        }

        private void ReturnedTick(int now)
        {
            if (!ChildHere(Role.Child))
            {
                return;
            }

            Map map = child.Map;
            if (map == null)
            {
                return;
            }

            if (now >= lateTick && lateTick > 0)
            {
                FireRaid(map, secondWave ? 0.75f : truce ? 0.9f : 1.2f);
                if (!secondWave)
                {
                    Send("LastNight", LetterDefOf.ThreatBig, child, child.LabelShort);
                }

                lateTick = secondWave || truce ? -1 : now + 9000;
                secondWave = true;
                return;
            }

            if (now % PulseTicks == 0)
            {
                Pulse(map, false);
            }

            if (lateTick < 0 && now % 600 == 0 && (!child.Downed && !Threatened(map) || now - lateStart > 6 * Day))
            {
                OfferChoice(now);
            }
        }

        // 아이의 힘. 다정하게 자란 아이는 적만, 그러지 못한 아이는 곁에 있는 사람도 다치게 합니다.
        private void Pulse(Map map, bool hostile)
        {
            if (child.Downed || !child.Spawned || !Threatened(map))
            {
                return;
            }

            List<Pawn> targets = map.mapPawns.AllPawnsSpawned.Where(p => p != child && p.RaceProps.IsFlesh && !p.Downed && Struck(p, hostile))
                .InRandomOrder().Take(Kind ? 4 : 6).ToList();
            if (targets.Count == 0)
            {
                return;
            }

            FleckMaker.Static(child.Position, map, FleckDefOf.PsycastAreaEffect, 6f);
            foreach (Pawn pawn in targets)
            {
                FleckMaker.Static(pawn.Position, map, FleckDefOf.PsycastAreaEffect, 1.5f);
                if (cry == Cry.Dream)
                {
                    pawn.stances?.stunner?.StunFor(240, child, false);
                    continue;
                }

                HediffDef harm = cry == Cry.Cold ? HediffDefOf.Hypothermia : HediffDefOf.ToxicBuildup;
                float now = pawn.health.hediffSet.GetFirstHediffOfDef(harm)?.Severity ?? 0f;
                if (pawn.Faction != Faction.OfPlayer || now < 0.45f)
                {
                    HealthUtility.AdjustSeverity(pawn, harm, 0.13f);
                }
            }
        }

        private bool Struck(Pawn pawn, bool hostile)
        {
            if (hostile)
            {
                return pawn.Faction == Faction.OfPlayer && pawn.Position.InHorDistOf(child.Position, 16f);
            }

            if (pawn.HostileTo(Faction.OfPlayer))
            {
                return pawn.Position.InHorDistOf(child.Position, PulseRadius);
            }

            return !Kind && pawn.Faction == Faction.OfPlayer && pawn.Position.InHorDistOf(child.Position, 9f) && Rand.Chance(0.35f);
        }

        // 아이가 사라졌으면 이야기를 맺고 false. 쓰러졌다 일어났으면 다시 손님으로 머물게 합니다.
        private bool ChildHere(Role role)
        {
            if (child == null || child.Dead)
            {
                EndStory("EndDead", LetterDefOf.NegativeEvent);
                return false;
            }

            if (OffMap(child))
            {
                EndStory("EndGone", LetterDefOf.NegativeEvent);
                return false;
            }

            if (child.Spawned && !child.Downed && JobOf(child) == null && child.Faction != Faction.OfPlayer && child.guest?.IsPrisoner != true
                && !child.HostileTo(Faction.OfPlayer) && !child.InMentalState && !HealthAIUtility.ShouldSeekMedicalRest(child))
            {
                if (child.HostFaction != null)
                {
                    child.guest.SetGuestStatus(null);
                }

                child.GetLord()?.Notify_PawnLost(child, PawnLostCondition.ForcedToJoinOtherLord);
                LordMaker.MakeNewLord(child.Faction, new LordJob_Stranger(role, Shelter(child.Map), child.Position), child.Map, new List<Pawn> { child });
            }

            return true;
        }

        private bool ReturnHostile(Map map, int now)
        {
            List<Pawn> raiders = FireRaid(map, 1.1f);
            Pawn leader = raiders.Where(p => p.GetLord() != null).RandomElementWithFallback();
            if (leader == null)
            {
                return false; // 습격을 낼 수 없으면 손님으로 옵니다.
            }

            child = MakeChild(leader.Faction, map);
            GenSpawn.Spawn(child, CellFinder.RandomClosewalkCellNear(leader.Position, map, 4), map);
            leader.GetLord().AddPawn(child);
            act = Act.Hostile;
            lateStart = now;
            Send("ReturnHostile", LetterDefOf.ThreatBig, child, child.LabelShort);
            return true;
        }

        private void HostileTick(int now)
        {
            if (!ChildHere(Role.Child))
            {
                return;
            }

            Map map = child.MapHeld;
            if (child.Spawned && now % PulseTicks == 0 && child.HostileTo(Faction.OfPlayer) && child.guest?.IsPrisoner != true)
            {
                Pulse(map, true);
            }

            if ((child.Downed || child.guest?.IsPrisoner == true || child.Faction == Faction.OfPlayer) && now % 600 == 0 && Ready(map, lateStart, now))
            {
                OfferChoice(now);
            }
        }

        private void OfferChoice(int now)
        {
            bool came = act == Act.Hostile;
            act = Act.Choice;
            lateStart = now;
            ChoiceLetter_Final letter = (ChoiceLetter_Final)LetterMaker.MakeLetter("UntilIReturn_FinalLabel".Translate(),
                ("UntilIReturn_Final" + (came ? "Hostile" : NatureKey)).Translate(child.LabelShort), StoryDefOf.UntilIReturn_FinalLetter,
                new LookTargets(child));
            letter.title = letter.Label;
            Find.LetterStack.ReceiveLetter(letter);
        }

        private void ChoiceTick(int now)
        {
            if (ChildHere(Role.Child) && now - lateStart > 4 * Day)
            {
                ResolveFinal(FinalChoice.Free);
            }
        }

        public void ResolveFinal(FinalChoice choice)
        {
            if (act != Act.Choice || child == null || child.Dead || child.MapHeld == null)
            {
                return;
            }

            Map map = child.MapHeld;
            IntVec3 at = child.PositionHeld;
            if (choice == FinalChoice.Tree && PilgrimUtility.FindTree(map) != null)
            {
                act = Act.Farewell; // 나무까지 걸어간 뒤 FinishFarewell에서 맺습니다.
                lateStart = Now;
                return;
            }

            Hediff unfinished = child.health.hediffSet.GetFirstHediffOfDef(StoryDefOf.UntilIReturn_Unfinished);
            if (unfinished != null)
            {
                child.health.RemoveHediff(unfinished);
            }

            Lord lord = JobOf(child)?.lord;
            Pawn companion = lord?.ownedPawns.FirstOrDefault(p => p == owner && p != child);
            if (choice == FinalChoice.Stay)
            {
                RecruitUtility.Recruit(child, Faction.OfPlayer, null);
                if (companion != null)
                {
                    RecruitUtility.Recruit(companion, Faction.OfPlayer, null);
                }

                EndStory("EndStay" + NatureKey, LetterDefOf.PositiveEvent);
                return;
            }

            Thing gift = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(new[] { "ArchotechEye", "ArchotechArm", "ArchotechLeg" }.RandomElement()));
            GenPlace.TryPlaceThing(gift, at, map, ThingPlaceMode.Near);
            if (lord != null)
            {
                lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
            }
            else
            {
                Vanish(at, map);
            }

            EndStory("EndFree" + NatureKey, LetterDefOf.PositiveEvent, gift);
        }

        private void FinishFarewell(Thing tree, Map map)
        {
            IntVec3 at = tree?.Position ?? child.PositionHeld;
            if (tree != null)
            {
                GrowAround(tree, map);
            }

            Lord lord = JobOf(child)?.lord;
            Vanish(at, map);
            if (lord != null && lord.ownedPawns.Count > 0)
            {
                lord.ReceiveMemo(LordJob_Stranger.LeaveMemo); // 함께 온 사람은 걸어서 떠납니다.
            }

            Thing gift = ThingMaker.MakeThing(ThingDefOf.PsychicAmplifier);
            GenPlace.TryPlaceThing(gift, at, map, ThingPlaceMode.Near);
            EndStory("EndTree" + NatureKey, LetterDefOf.PositiveEvent, gift);
        }

        private void Vanish(IntVec3 at, Map map)
        {
            FleckMaker.Static(at, map, FleckDefOf.PsycastAreaEffect, 8f);
            if (child.Spawned)
            {
                child.DeSpawn();
            }

            child.holdingOwner?.Remove(child);
            Find.WorldPawns.PassToWorld(child, PawnDiscardDecideMode.Discard);
        }

        private void EndStory(string key, LetterDef def, Thing look = null)
        {
            string name = child?.LabelShort ?? "";
            Send(key, def, look != null ? new LookTargets(look) : child != null && child.Spawned ? new LookTargets(child) : LookTargets.Invalid, name);
            act = Act.None;
            phase = Phase.Done;
            Find.WorldPawns.ForcefullyKeptPawns.Remove(owner);
        }

        private void SkipYearsWait()
        {
            if (act == Act.Waiting || act == Act.Omen || act == Act.Returned && lateTick > 0)
            {
                lateTick = Now;
            }

            if (lateRaidTick > 0)
            {
                lateRaidTick = Now;
            }
        }

        private void ExposeYears()
        {
            Scribe_Values.Look(ref act, "act");
            Scribe_Values.Look(ref route, "route");
            Scribe_Values.Look(ref copyGenuine, "copyGenuine");
            Scribe_Values.Look(ref envoyHonest, "envoyHonest");
            Scribe_References.Look(ref child, "child");
            Scribe_Values.Look(ref score, "score");
            Scribe_Values.Look(ref opened, "opened");
            Scribe_Values.Look(ref watchHinted, "watchHinted");
            Scribe_Values.Look(ref truce, "truce");
            Scribe_Values.Look(ref rescued, "rescued");
            Scribe_Values.Look(ref spoke, "spoke");
            Scribe_Values.Look(ref hiding, "hiding");
            Scribe_Values.Look(ref secondWave, "secondWave");
            Scribe_Collections.Look(ref lessons, "lessons", LookMode.Value);
            Scribe_Values.Look(ref lesson, "lesson");
            Scribe_References.Look(ref copy, "copy");
            Scribe_Values.Look(ref lateTick, "lateTick", -1);
            Scribe_Values.Look(ref lateStart, "lateStart", -1);
            Scribe_Values.Look(ref lateRaidTick, "lateRaidTick", -1);
            Scribe_Values.Look(ref ambushTick, "ambushTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                lessons = lessons ?? new List<Lesson>();
                if (phase == Phase.Done && route == Route.None)
                {
                    phase = Phase.Growing; // 1년 차만 있던 때에 끝난 저장파일
                    BeginYears(Route.Away, 20);
                }

                if (act == Act.None && (phase == Phase.Settled || phase == Phase.Growing))
                {
                    BeginYears(Route.Home, 20); // 2년 차가 없던 저장파일
                }
            }

            ExposeBranches();
        }
    }
}
