using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace EnemyTactics
{
    // 비교 전투: 장비와 전투 기술이 같은 두 편이 현재 맵의 양쪽 가장자리에서 들어와 싸우고, 한쪽에만 이 모드를 적용합니다.
    // 참가자는 서로만 적으로 봅니다. 정착민, 포탑, 기지는 공격하지도 공격받지도 않습니다(빗나간 총알은 맞을 수 있음).
    public static class BattleTest
    {
        private const int CheckInterval = 60;
        private const int TimeoutTicks = 30000;
        private const int EdgeTries = 40;

        private const int PlayerCount = 3;
        private const int PlayerShooting = 15;
        private const int PlayerGoJuice = 3;
        private const int PlayerSpawnRadius = 10;

        private static readonly string[] PlayerApparel = { "Apparel_TribalA", "Apparel_Bandolier" }; // 몸싸개, 탄약대(Biotech)

        private static readonly int[] Sizes = { 12, 50, 100 };
        private static readonly int[] RaiderCounts = { 25, 50 };
        private static readonly string[] MeleeWeapons = { "MeleeWeapon_LongSword", "MeleeWeapon_Mace", "MeleeWeapon_Gladius" };
        // 순서대로 나눠 줍니다. 저격소총은 열 명 중 한 명 정도입니다.
        private static readonly string[] RangedWeapons =
        {
            "Gun_AssaultRifle", "Gun_BoltActionRifle", "Gun_LMG", "Gun_PumpShotgun", "Gun_AssaultRifle",
            "Gun_SniperRifle", "Gun_BoltActionRifle", "Gun_LMG", "Gun_PumpShotgun", "Gun_AssaultRifle"
        };

        private class Series
        {
            public string label;
            public List<string> weapons;
            public Map map;
            public string playerWeapon;  // 직접 조종하는 시험이면 정착민의 무기, 아니면 null
            public Precept_Role role;    // 시험용 정착민의 사격 전문가 역할. Ideology가 없으면 null
            public Faction factionOn;    // 이번 판의 세력
            public Faction factionOff;
            public int rounds;
            public int round;
            public int winsOn;
            public int winsOff;
            public int draws;
            public int standingOn;
            public int standingOff;
            public long ticks;
            public float damageOn;      // 적용 쪽이 적에게 준 피해
            public float damageOff;
            public float friendlyOn;    // 적용 쪽이 아군에게 준 피해
            public float friendlyOff;

            // 이번 판
            public bool fighting;
            public int startTick;
            public List<Pawn> on = new List<Pawn>();
            public List<Pawn> off = new List<Pawn>();
            public readonly List<Thing> items = new List<Thing>(); // 끝나고 치울 무기와 옷
        }

        private static readonly Dictionary<Pawn, bool> Fighters = new Dictionary<Pawn, bool>(); // 값: 모드 적용 여부
        private static Series running;

        public static bool IsTestPawn(Pawn pawn)
        {
            return Fighters.Count > 0 && pawn != null && Fighters.ContainsKey(pawn);
        }

        public static bool Applies(Pawn pawn)
        {
            return Fighters.TryGetValue(pawn, out bool on) && on;
        }

        // 참가자가 끼어 있으면 true. hostile은 서로 다른 편일 때만 true입니다.
        public static bool OverridesHostility(Thing a, Thing b, out bool hostile)
        {
            hostile = false;
            if (Fighters.Count == 0)
            {
                return false;
            }

            bool sideA = false;
            bool sideB = false;
            bool testA = a is Pawn pawnA && Fighters.TryGetValue(pawnA, out sideA);
            bool testB = b is Pawn pawnB && Fighters.TryGetValue(pawnB, out sideB);
            hostile = testA && testB && sideA != sideB;
            return testA || testB;
        }

        // 참가자가 적으로 보는 세력
        public static Faction EnemyFactionOf(Pawn pawn)
        {
            return Applies(pawn) ? running?.factionOff : running?.factionOn;
        }

        public static void DrawSideLabel(Pawn pawn, float offset)
        {
            if (!pawn.Spawned || pawn.Downed || pawn.Faction == Faction.OfPlayer)
            {
                return;
            }

            bool on = Applies(pawn);
            string label = (on ? "EnemyTactics_TestOn" : "EnemyTactics_TestOff").Translate();
            FireSquad squad = on ? CombatPlanner.SquadOf(pawn) : null;
            if (squad != null)
            {
                label += " " + "EnemyTactics_SquadLabel".Translate(squad.number);
            }

            GenMapUI.DrawThingLabel(GenMapUI.LabelDrawPosFor(pawn, offset), label, on ? Color.green : new Color(1f, 0.6f, 0.4f));
        }

        [DebugAction("Enemy Tactics", "Comparison battle...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static List<DebugActionNode> ComparisonBattle()
        {
            List<DebugActionNode> nodes = new List<DebugActionNode>();
            foreach (int size in Sizes)
            {
                AddKind(nodes, "EnemyTactics_TestMelee".Translate(size), Weapons(MeleeWeapons, size));
                AddKind(nodes, "EnemyTactics_TestRanged".Translate(size), Weapons(RangedWeapons, size));
                AddKind(nodes, "EnemyTactics_TestMixed".Translate(size), Weapons(MeleeWeapons, size / 2).Concat(Weapons(RangedWeapons, size / 2)).ToList());
            }

            return nodes;
        }

        // 플레이어가 정착민 3명을 직접 조종해 이 모드를 적용한 습격자와 싸웁니다.
        [DebugAction("Enemy Tactics", "Player battle...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static List<DebugActionNode> PlayerBattle()
        {
            List<DebugActionNode> nodes = new List<DebugActionNode>();
            foreach (int count in RaiderCounts)
            {
                foreach (string weapon in new[] { "Gun_SniperRifle", "Gun_AssaultRifle" })
                {
                    List<string> raiders = Weapons(MeleeWeapons, count / 2).Concat(Weapons(RangedWeapons, count - count / 2)).ToList();
                    string label = "EnemyTactics_TestPlayer".Translate(PlayerCount, count, DefDatabase<ThingDef>.GetNamed(weapon).label);
                    string localWeapon = weapon;
                    nodes.Add(new DebugActionNode(label, DebugActionType.Action, () => Begin(label, raiders, 1, localWeapon)));
                }
            }

            return nodes;
        }

        [DebugAction("Enemy Tactics", "Stop battle", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void StopBattle()
        {
            if (running == null)
            {
                return;
            }

            Series series = running;
            running = null;
            series.fighting = false;
            CleanUp(series);
        }

        private static List<string> Weapons(string[] options, int count)
        {
            return Enumerable.Range(0, count).Select(i => options[i * options.Length / count]).ToList();
        }

        private static void AddKind(List<DebugActionNode> nodes, string label, List<string> weapons)
        {
            DebugActionNode node = new DebugActionNode(label);
            foreach (int rounds in new[] { 1, 10 })
            {
                int localRounds = rounds;
                node.AddChild(new DebugActionNode("EnemyTactics_TestRounds".Translate(rounds), DebugActionType.Action,
                    () => Begin(label, weapons, localRounds)));
            }

            nodes.Add(node);
        }

        private static void Begin(string label, List<string> weapons, int rounds, string playerWeapon = null)
        {
            if (running != null && Find.Maps.Contains(running.map))
            {
                Messages.Message("EnemyTactics_TestBusy".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            Fighters.Clear();
            running = new Series { label = label, weapons = weapons, rounds = rounds, map = Find.CurrentMap, playerWeapon = playerWeapon };
            QueueRound(running);
        }

        private static void QueueRound(Series series)
        {
            LongEventHandler.QueueLongEvent(() => StartRound(series), "EnemyTactics_TestPreparing", false, null);
        }

        private static void StartRound(Series series)
        {
            if (running != series || !Find.Maps.Contains(series.map))
            {
                return;
            }

            if (series.playerWeapon != null)
            {
                StartPlayerRound(series);
                return;
            }

            if (!TryFindEntries(series.map, out IntVec3 first, out IntVec3 second))
            {
                running = null;
                Messages.Message("EnemyTactics_TestNoEntry".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            // 출발 위치와 세력의 유불리가 섞이도록 판마다 적용하는 편을 바꿉니다.
            series.round++;
            bool firstOn = series.round % 2 == 1;
            series.factionOn = firstOn ? Faction.OfAncients : Faction.OfAncientsHostile;
            series.factionOff = firstOn ? Faction.OfAncientsHostile : Faction.OfAncients;
            List<Pawn> firstTeam = Generate(series.weapons.Count, Faction.OfAncients, firstOn);
            List<Pawn> secondTeam = Generate(series.weapons.Count, Faction.OfAncientsHostile, !firstOn);
            for (int i = 0; i < series.weapons.Count; i++)
            {
                Equalize(firstTeam[i], secondTeam[i], DefDatabase<ThingDef>.GetNamed(series.weapons[i]), series.items);
            }

            series.on = firstOn ? firstTeam : secondTeam;
            series.off = firstOn ? secondTeam : firstTeam;
            Enter(firstTeam, first, series.map);
            Enter(secondTeam, second, series.map);
            series.startTick = Find.TickManager.TicksGame;
            series.fighting = true;
            if (series.round == 1)
            {
                BattleLog.Start(series.label);
                BattleLog.StartFriendlyFire(series.label);
            }

            CameraJumper.TryJump(firstOn ? first : second, series.map);
        }

        private static void StartPlayerRound(Series series)
        {
            Map map = series.map;
            if (!CellFinder.TryFindRandomCellNear(Find.CameraDriver.MapPosition, map, PlayerSpawnRadius,
                    c => c.Standable(map) && !c.Fogged(map) && !c.Roofed(map), out IntVec3 start)
                || !TryFindFarEdge(map, start, out IntVec3 entry))
            {
                running = null;
                Messages.Message("EnemyTactics_TestNoEntry".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }

            series.round++;
            series.factionOn = Faction.OfAncientsHostile;
            series.factionOff = Faction.OfPlayer;
            series.on = Generate(series.weapons.Count, Faction.OfAncientsHostile, true);
            for (int i = 0; i < series.on.Count; i++)
            {
                Arm(series.on[i], series.weapons[i], series.items);
                series.items.AddRange(series.on[i].apparel.WornApparel);
            }

            series.role = MakeSpecialistRole();
            for (int i = 0; i < PlayerCount; i++)
            {
                Pawn colonist = GenerateColonist(series);
                series.off.Add(colonist);
                GenSpawn.Spawn(colonist, CellFinder.RandomClosewalkCellNear(start, map, 3), map, Rot4.Random);
                colonist.drafter.Drafted = true;
            }

            Enter(series.on, entry, map);
            series.startTick = Find.TickManager.TicksGame;
            series.fighting = true;
            BattleLog.Start(series.label);
            BattleLog.StartFriendlyFire(series.label);
            Find.TickManager.Pause();
            CameraJumper.TryJump(start, map);
        }

        // 직접 조종하는 시험 중에는 시험용 정착민의 이념이 정착지의 이념 목록에 들어가지 않게 합니다.
        public static bool HidesTestIdeo => running?.playerWeapon != null;

        // 사격 전문가 역할이 있는 시험 전용 이념. 정착지와 다른 세력의 이념은 바꾸지 않고, 끝나면 지웁니다.
        private static Precept_Role MakeSpecialistRole()
        {
            PreceptDef roleDef = DefDatabase<PreceptDef>.GetNamedSilentFail("IdeoRole_ShootingSpecialist");
            if (!ModsConfig.IdeologyActive || roleDef == null)
            {
                return null;
            }

            // 고주스를 거부하지 않도록 약물을 막는 계율은 뺍니다.
            List<PreceptDef> drugRules = DefDatabase<PreceptDef>.AllDefs.Where(d => d.issue?.defName == "DrugUse").ToList();
            Ideo ideo = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(Faction.OfPlayer.def, disallowedPrecepts: drugRules,
                forceNoWeaponPreference: true, name: "EnemyTactics_TestIdeoName".Translate(), hidden: true, requiredPreceptsOnly: true));
            Find.IdeoManager.Add(ideo);
            if (ideo.GetPrecept(roleDef) == null)
            {
                ideo.AddPrecept(PreceptMaker.MakePrecept(roleDef), true, Faction.OfPlayer.def, null);
            }

            return ideo.GetPrecept(roleDef) as Precept_Role;
        }

        // 건강하고 특성이 없는 사격 전문가
        private static Pawn GenerateColonist(Series series)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, PawnGenerationContext.NonPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
                fixedIdeo: series.role?.ideo ?? Faction.OfPlayer.ideos?.PrimaryIdeo));
            Fighters[pawn] = false;
            foreach (Trait trait in pawn.story.traits.allTraits.ToList())
            {
                pawn.story.traits.RemoveTrait(trait);
            }

            pawn.health.RemoveAllHediffs();
            pawn.skills.GetSkill(SkillDefOf.Shooting).Level = PlayerShooting;
            if (series.role != null && series.role.RequirementsMet(pawn))
            {
                series.role.Assign(pawn, false);
            }
            else
            {
                // 역할을 줄 수 없으면 수치가 같은 상태 효과로 대신합니다.
                pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed("EnemyTactics_TestShootingSpecialist"));
            }

            Arm(pawn, series.playerWeapon, series.items);
            pawn.apparel.DestroyAll(DestroyMode.Vanish);
            foreach (ThingDef def in PlayerApparel.Select(DefDatabase<ThingDef>.GetNamedSilentFail).Where(d => d != null))
            {
                pawn.apparel.Wear((Apparel)Make(def, ThingDefOf.Cloth, QualityCategory.Normal), false, false);
            }

            series.items.AddRange(pawn.apparel.WornApparel);
            Thing juice = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("GoJuice"));
            juice.stackCount = PlayerGoJuice;
            pawn.inventory.innerContainer.TryAdd(juice);
            series.items.Add(juice);
            return pawn;
        }

        // 서로 걸어서 닿을 수 있는 가장자리 두 곳. 여러 번 골라 가장 먼 쪽을 씁니다.
        private static bool TryFindEntries(Map map, out IntVec3 first, out IntVec3 second)
        {
            second = IntVec3.Invalid;
            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                map, CellFinder.EdgeRoadChance_Ignore, out first))
            {
                return false;
            }

            return TryFindFarEdge(map, first, out second);
        }

        private static bool TryFindFarEdge(Map map, IntVec3 start, out IntVec3 second)
        {
            second = IntVec3.Invalid;
            for (int i = 0; i < EdgeTries; i++)
            {
                if (CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map)
                        && map.reachability.CanReach(start, c, PathEndMode.OnCell, TraverseParms.For(TraverseMode.NoPassClosedDoors)),
                    map, CellFinder.EdgeRoadChance_Ignore, out IntVec3 cell)
                    && (!second.IsValid || cell.DistanceToSquared(start) > second.DistanceToSquared(start)))
                {
                    second = cell;
                }
            }

            return second.IsValid;
        }

        private static List<Pawn> Generate(int count, Faction faction, bool on)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed("Mercenary_Gunner");
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                // 정착민의 가족이 나오면 전투 뒤에 슬퍼하므로 관계를 만들지 않습니다.
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer,
                    forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true));
                Fighters[pawn] = on; // 맵에 나오기 전에 등록해야 정착민의 적 목록에 오르지 않습니다.
                pawns.Add(pawn);
            }

            return pawns;
        }

        private static void Enter(List<Pawn> pawns, IntVec3 spot, Map map)
        {
            int radius = Mathf.CeilToInt(Mathf.Sqrt(pawns.Count)) + 4;
            foreach (Pawn pawn in pawns)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(spot, map, radius), map, Rot4.Random);
            }

            LordMaker.MakeNewLord(pawns[0].Faction, new LordJob_BattleTest(), map, pawns);
        }

        // 두 사람의 무기, 옷, 전투 기술을 똑같이 맞춥니다. 특성과 건강 상태는 맞추지 않습니다.
        private static void Equalize(Pawn a, Pawn b, ThingDef weapon, List<Thing> items)
        {
            Arm(a, weapon.defName, items);
            Arm(b, weapon.defName, items);

            foreach (SkillDef skill in new[] { SkillDefOf.Shooting, SkillDefOf.Melee })
            {
                b.skills.GetSkill(skill).Level = a.skills.GetSkill(skill).Level;
            }

            // 휴대용 저각 보호막은 총알을 막아 비교를 흐리므로 뺍니다.
            foreach (Apparel shield in a.apparel.WornApparel.Where(w => w.def.defName == "Apparel_PackBroadshield").ToList())
            {
                shield.Destroy();
            }

            b.apparel.DestroyAll(DestroyMode.Vanish);
            foreach (Apparel worn in a.apparel.WornApparel)
            {
                worn.TryGetQuality(out QualityCategory quality);
                Apparel copy = (Apparel)Make(worn.def, worn.Stuff, quality);
                copy.HitPoints = worn.HitPoints;
                b.apparel.Wear(copy, false, false);
                items.Add(worn);
                items.Add(copy);
            }
        }

        private static void Arm(Pawn pawn, string weaponName, List<Thing> items)
        {
            ThingDef weapon = DefDatabase<ThingDef>.GetNamed(weaponName);
            pawn.equipment.DestroyAllEquipment(DestroyMode.Vanish);
            ThingWithComps made = (ThingWithComps)Make(weapon, weapon.MadeFromStuff ? ThingDefOf.Steel : null, QualityCategory.Normal);
            pawn.equipment.AddEquipment(made);
            items.Add(made);
            pawn.inventory.DestroyAll(DestroyMode.Vanish); // 전투 약물 등
        }

        private static Thing Make(ThingDef def, ThingDef stuff, QualityCategory quality)
        {
            Thing thing = ThingMaker.MakeThing(def, stuff);
            thing.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Outsider);
            return thing;
        }

        // 매 틱 불리므로 진행 중일 때만 일정 간격으로 확인합니다.
        public static void Tick()
        {
            if (running == null || !running.fighting || Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }

            Series series = running;
            if (!Find.Maps.Contains(series.map))
            {
                Fighters.Clear(); // 다른 저장 파일을 불러옴
                running = null;
                return;
            }

            int on = Standing(series.on);
            int off = Standing(series.off);
            int ticks = Find.TickManager.TicksGame - series.startTick;
            if (series.round == 1 && Find.TickManager.TicksGame % BattleLog.Interval == 0)
            {
                BattleLog.Sample(ticks, series.on, series.off);
            }

            if (on == 0 || off == 0 || (ticks > TimeoutTicks && series.playerWeapon == null))
            {
                EndRound(series, on, off, ticks);
            }
        }

        private static void EndRound(Series series, int on, int off, int ticks)
        {
            series.fighting = false;
            if (series.playerWeapon != null)
            {
                FinishPlayer(series, on, off, ticks);
                return;
            }

            series.standingOn += on;
            series.standingOff += off;
            series.ticks += ticks;

            string winner;
            if ((on == 0) == (off == 0))
            {
                series.draws++;
                winner = "EnemyTactics_TestDraw".Translate();
            }
            else if (on > 0)
            {
                series.winsOn++;
                winner = "EnemyTactics_TestWinOn".Translate();
            }
            else
            {
                series.winsOff++;
                winner = "EnemyTactics_TestWinOff".Translate();
            }

            Messages.Message("EnemyTactics_TestRoundResult".Translate(series.round, series.rounds, winner, on, off), MessageTypeDefOf.NeutralEvent, false);
            LongEventHandler.QueueLongEvent(() =>
            {
                CleanUp(series);
                if (series.round < series.rounds)
                {
                    StartRound(series);
                }
                else
                {
                    Finish(series);
                }
            }, "EnemyTactics_TestPreparing", false, null);
        }

        private static void FinishPlayer(Series series, int raiders, int colonists, int ticks)
        {
            string text = "EnemyTactics_TestPlayerSummary".Translate(series.label,
                (raiders == 0 ? "EnemyTactics_TestPlayerWon" : "EnemyTactics_TestPlayerLost").Translate(),
                colonists, raiders, Mathf.RoundToInt(ticks / 60f), Mathf.RoundToInt(series.damageOff), Mathf.RoundToInt(series.damageOn));
            Log.Message("[Enemy Tactics] " + text);

            // 결과 창을 닫으면 치웁니다.
            System.Action close = () =>
            {
                if (running == series)
                {
                    running = null;
                    CleanUp(series);
                }
            };
            Find.WindowStack.Add(new Dialog_MessageBox(text, null, close, acceptAction: close, cancelAction: close));
        }

        // 참가자, 시체, 떨어진 무기와 옷을 치웁니다. 핏자국은 남습니다.
        private static void CleanUp(Series series)
        {
            foreach (Pawn pawn in series.off.Where(p => series.role != null && series.role.IsAssigned(p)))
            {
                series.role.Unassign(pawn, false);
            }

            foreach (Pawn pawn in series.on.Concat(series.off))
            {
                if (pawn.Corpse != null && !pawn.Corpse.Destroyed)
                {
                    pawn.Corpse.Destroy();
                }
                else if (!pawn.Destroyed)
                {
                    pawn.Destroy();
                }
            }

            foreach (Thing item in series.items.Where(i => !i.Destroyed))
            {
                item.Destroy();
            }

            series.on.Clear();
            series.off.Clear();
            series.items.Clear();
            Fighters.Clear();
            if (series.role != null)
            {
                Ideo ideo = series.role.ideo;
                series.role = null;
                Faction.OfPlayer.ideos.RecalculateIdeosBasedOnPlayerPawns();
                if (!Find.FactionManager.AllFactions.Any(f => f.ideos != null && f.ideos.AllIdeos.Contains(ideo))
                    && !PawnsFinder.AllMaps.Any(p => p.Ideo == ideo))
                {
                    Find.IdeoManager.Remove(ideo);
                }
            }
        }

        private static int Standing(List<Pawn> pawns)
        {
            return pawns.Count(p => p.Spawned && !p.Dead && !p.Downed);
        }

        private static void Finish(Series series)
        {
            running = null;
            string text = "EnemyTactics_TestSummary".Translate(series.label, series.winsOn, series.winsOff, series.draws,
                Average(series.standingOn, series.rounds), Average(series.standingOff, series.rounds),
                Mathf.RoundToInt(series.ticks / 60f / series.rounds));
            text += "\n\n" + "EnemyTactics_TestDamage".Translate(Mathf.RoundToInt(series.damageOn / series.rounds),
                Mathf.RoundToInt(series.damageOff / series.rounds), Mathf.RoundToInt(series.friendlyOn / series.rounds),
                Mathf.RoundToInt(series.friendlyOff / series.rounds));
            Log.Message("[Enemy Tactics] " + text);
            Find.WindowStack.Add(new Dialog_MessageBox(text));
        }

        public static void AddDamage(Pawn attacker, Pawn victim, Thing target, float amount)
        {
            if (running == null || !running.fighting || attacker == victim || !IsTestPawn(attacker) || !IsTestPawn(victim))
            {
                return;
            }

            bool on = Applies(attacker);
            bool friendly = on == Applies(victim);
            if (friendly && amount > 0f)
            {
                BattleLog.FriendlyHit(running.round, Find.TickManager.TicksGame - running.startTick, on, attacker, victim, target, amount);
            }

            if (on && friendly) running.friendlyOn += amount;
            else if (on) running.damageOn += amount;
            else if (friendly) running.friendlyOff += amount;
            else running.damageOff += amount;
        }

        private static string Average(int total, int rounds)
        {
            return (total / (float)rounds).ToString("0.#");
        }
    }

    // 도망이나 납치 없이 끝까지 싸웁니다.
    public class LordJob_BattleTest : LordJob
    {
        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            graph.StartingToil = new LordToil_BattleTest();
            return graph;
        }
    }

    // 습격과 같은 전투 AI를 쓰되, 기지를 부수는 행동은 뺀 임무를 줍니다.
    public class LordToil_BattleTest : LordToil
    {
        // 게임은 플레이어와 적대가 아닌 세력에게만 전투 중 자가 치료를 허용합니다. 한쪽만 치료하지 않도록 둘 다 막습니다.
        public override bool AllowSelfTend => false;

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed("EnemyTactics_BattleTest");
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(duty);
            }
        }
    }

    // 비교 전투에서 적에게 준 피해와 아군 오사 피해를 셉니다.
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    public static class Patch_Thing_TakeDamage
    {
        public static void Postfix(Thing __instance, DamageInfo __0, DamageWorker.DamageResult __result)
        {
            if (__result != null && __instance is Pawn victim && __0.Instigator is Pawn attacker)
            {
                BattleTest.AddDamage(attacker, victim, __0.IntendedTarget, __result.totalDamageDealt);
            }
        }
    }

    // 정착민이 적은 정착지에서는 시험용 정착민의 이념이 주 이념이 되어 알림까지 뜨므로, 시험이 끝날 때까지 다시 세지 않습니다.
    [HarmonyPatch(typeof(FactionIdeosTracker), nameof(FactionIdeosTracker.RecalculateIdeosBasedOnPlayerPawns))]
    public static class Patch_FactionIdeosTracker_RecalculateIdeosBasedOnPlayerPawns
    {
        public static bool Prefix()
        {
            return !BattleTest.HidesTestIdeo;
        }
    }

    [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
    public static class Patch_TickManager_DoSingleTick
    {
        public static void Postfix()
        {
            BattleTest.Tick();
        }
    }

    // 참가자는 상대편만 적으로 봅니다.
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), typeof(Thing), typeof(Thing))]
    public static class Patch_GenHostility_HostileTo_Thing
    {
        public static void Postfix(Thing __0, Thing __1, ref bool __result)
        {
            if (BattleTest.OverridesHostility(__0, __1, out bool hostile))
            {
                __result = hostile;
            }
        }
    }

    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), typeof(Thing), typeof(Faction))]
    public static class Patch_GenHostility_HostileTo_Faction
    {
        public static void Postfix(Thing __0, Faction __1, ref bool __result)
        {
            if (__result && __0 is Pawn pawn && BattleTest.IsTestPawn(pawn))
            {
                __result = __1 != null && __1 == BattleTest.EnemyFactionOf(pawn);
            }
        }
    }

    // 세력 단위로 만든 적 목록에는 정착민이 섞여 있어, 참가자가 쓸 때는 상대편만 남깁니다.
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    public static class Patch_AttackTargetsCache_GetPotentialTargetsFor
    {
        public static void Postfix(IAttackTargetSearcher __0, List<IAttackTarget> __result)
        {
            if (__0?.Thing is Pawn pawn && BattleTest.IsTestPawn(pawn))
            {
                __result.RemoveAll(t => !BattleTest.OverridesHostility(pawn, t.Thing, out bool hostile) || !hostile);
            }
        }
    }
}
