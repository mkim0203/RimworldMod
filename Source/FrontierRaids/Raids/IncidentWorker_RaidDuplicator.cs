using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 22 (2026-12-24 사용자 요청, docs/tasks/RAID22.md): 복제술사. (Anomaly 필요)
    //   광신도(호락스)가 걸어 들어와 정착지 밖에 자리를 잡고, 복제술사(최대 5명)가 각자 3시간짜리 복제 의식을 2회 합니다.
    //   의식마다 가치가 가장 높은 정착민의 복제체가 습격자 편으로 나와 바닥의 무기를 듭니다. 모두 끝나면 돌격합니다.
    //   복제술사가 한 명이라도 맞으면 전체가 바로 돌격합니다.
    //   진행은 RaidPawnTask_DuplicationRitual(술사마다 하나)과 LordJob_DuplicatorRitual이 맡습니다.
    public class IncidentWorker_RaidDuplicator : IncidentWorker_FrontierRaid
    {
        public const int MaxDuplicators = 5;
        public const int WeaponsPerDuplicator = 2;
        private const float PointsPerDuplicator = 2000f;
        private const float CircleSpacing = 5.5f; // 의식 자리끼리 최소 거리(촛불 원 반지름 2.5칸)

        private readonly List<Pawn> arrived = new List<Pawn>();

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms) && Faction.OfHoraxCult != null && !InVacuum(parms.target as Map);
        }

        // 2026-12-25 사용자 결정: 궤도·소행성(진공 맵)에서는 발생하지 않음(복제체가 진공복 없이 나와 호흡 문제가 생김).
        private static bool InVacuum(Map map)
        {
            return map != null && map.Biome.inVacuum;
        }

        public override string ManualFailReason(Map map)
        {
            return InVacuum(map) ? "FrontierRaids_DuplicatorFailVacuum".Translate().ToString() : null;
        }

        protected override bool TryResolveRaidFaction(IncidentParms parms)
        {
            parms.faction = Faction.OfHoraxCult;
            return parms.faction != null;
        }

        public override void ResolveRaidStrategy(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack; // 도착 뒤 아래에서 의식 무리로 바꿉니다.
        }

        public override bool TryResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            return true;
        }

        public override void ResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (InVacuum(parms.target as Map))
            {
                return false; // 수동 발생도 막음
            }

            arrived.Clear();
            try
            {
                if (!base.TryExecuteWorker(parms))
                {
                    return false;
                }

                StartRitualLord(parms, (Map)parms.target);
                return true;
            }
            finally
            {
                arrived.Clear();
            }
        }

        // 무리(로드)는 이 다음에 만들어지므로 여기서는 폰만 기억합니다.
        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            arrived.AddRange(pawns);
        }

        // "즉시 공격" 문장은 이 습격과 맞지 않아 뺍니다.
        protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
        {
            string text = base.GetLetterText(parms, pawns);
            string strategyText = parms.raidStrategy?.arrivalTextEnemy;
            return strategyText.NullOrEmpty() ? text : text.Replace("\n\n" + strategyText, "");
        }

        private void StartRitualLord(IncidentParms parms, Map map)
        {
            List<Pawn> pawns = arrived.Where(p => p != null && p.Spawned && !p.Dead).ToList();
            int count = Mathf.Clamp(Mathf.FloorToInt(parms.points / PointsPerDuplicator), 1, MaxDuplicators);
            List<Pawn> duplicators = pawns.Where(p => p.RaceProps.Humanlike && !p.Downed)
                .OrderByDescending(p => p.kindDef.isGoodPsychicRitualInvoker)
                .ThenByDescending(p => p.kindDef.combatPower)
                .Take(count)
                .ToList();
            if (duplicators.Count == 0)
            {
                return; // 기본 돌격 그대로
            }

            // 2026-12-24 사용자 결정: 공성처럼 자리를 찾아 이동하지 않고, 들어온 자리에서 바로 의식을 합니다.
            IntVec3 spot = duplicators[0].Position;

            // 방금 만들어진 돌격 무리를 해산합니다.
            foreach (Pawn pawn in pawns)
            {
                Lord old = pawn.GetLord();
                old?.RemovePawn(pawn);
                if (old != null && old.ownedPawns.Count == 0 && map.lordManager.lords.Contains(old))
                {
                    map.lordManager.RemoveLord(old);
                }
            }

            List<IntVec3> cells = RitualCells(duplicators, map);
            Lord lord = LordMaker.MakeNewLord(parms.faction, new LordJob_DuplicatorRitual(spot, duplicators, cells), map, pawns);

            LordToil_DuplicatorRitual.EndOldJobs(lord);

            Pawn target = DuplicationUtility.BestColonist(map);
            foreach (Pawn duplicator in duplicators)
            {
                // 2026-12-24 사용자 결정: 구분용 아이콘 + 옷·머리를 본인 선호색으로.
                FrontierRaidUtility.RaidComp(map).MarkDuplicator(duplicator);
                FrontierRaidUtility.DyeApparelFavoriteColor(duplicator);

                RaidPawnTask_DuplicationRitual task = new RaidPawnTask_DuplicationRitual { pawn = duplicator, lord = lord };
                for (int i = 0; i < WeaponsPerDuplicator; i++)
                {
                    Thing weapon = DuplicationUtility.MakeWeaponFor(target);
                    if (weapon != null && duplicator.inventory.innerContainer.TryAdd(weapon))
                    {
                        task.weapons.Add(weapon);
                    }
                }

                FrontierRaidUtility.RaidComp(map).AddTask(task);
            }
        }

        // 술사가 서 있는 자리가 곧 의식 자리. 촛불 원이 겹치면 그 근처에서 겹치지 않는 가장 가까운 칸으로 몇 칸만 옮깁니다.
        private static List<IntVec3> RitualCells(List<Pawn> duplicators, Map map)
        {
            List<IntVec3> cells = new List<IntVec3>();
            foreach (Pawn duplicator in duplicators)
            {
                IntVec3 start = duplicator.Position;
                IntVec3 found = start;
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(start, 10f, true))
                {
                    if (cell.InBounds(map) && cell.Standable(map) && !cells.Any(c => c.InHorDistOf(cell, CircleSpacing))
                        && map.reachability.CanReach(start, cell, PathEndMode.OnCell, TraverseParms.For(TraverseMode.NoPassClosedDoors)))
                    {
                        found = cell;
                        break;
                    }
                }

                cells.Add(found);
            }

            return cells;
        }
    }

    // 호위용: 가까이 온 폰만 상대합니다. 포탑 같은 건물은 노리지 않아 의식 자리를 떠나지 않습니다(2026-12-24 사용자 요청).
    public class JobGiver_GuardDuplicators : JobGiver_AIDefendPoint
    {
        protected override bool ExtraTargetValidator(Pawn pawn, Thing target)
        {
            return target is Pawn && base.ExtraTargetValidator(pawn, target);
        }
    }
    public static class DuplicationUtility
    {
        private static readonly string[] RangedTags = { "SimpleGun", "IndustrialGunAdvanced" };
        private static readonly string[] MeleeTags = { "MedievalMeleeDecent", "MedievalMeleeAdvanced" };

        // 맵에 있는 가치가 가장 높은 정착민(노예·죄수·아이·변이체 제외).
        public static Pawn BestColonist(Map map)
        {
            return map.mapPawns.FreeColonistsSpawned
                .Where(p => !p.Dead && !p.IsSlave && !p.IsPrisoner && !p.IsMutant && p.DevelopmentalStage == DevelopmentalStage.Adult)
                .OrderByDescending(p => p.MarketValue)
                .FirstOrDefault();
        }

        // 복제 대상의 사격·격투 중 높은 기술에 맞는 무기.
        public static Thing MakeWeaponFor(Pawn target)
        {
            bool ranged = target?.skills == null
                || (target.skills.GetSkill(SkillDefOf.Shooting).Level >= target.skills.GetSkill(SkillDefOf.Melee).Level
                    && target.story?.traits?.HasTrait(TraitDefOf.Brawler) != true);
            string[] tags = ranged ? RangedTags : MeleeTags;
            if (!DefDatabase<ThingDef>.AllDefs
                .Where(d => d.IsWeapon && d.equipmentType == EquipmentType.Primary && !d.destroyOnDrop
                    && d.IsRangedWeapon == ranged && !IsExcluded(d) && d.weaponTags != null && d.weaponTags.Any(t => tags.Contains(t)))
                .TryRandomElement(out ThingDef def))
            {
                return MakeWoodenMace();
            }

            Thing weapon = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.RandomStuffByCommonalityFor(def, TechLevel.Industrial) : null);
            weapon.TryGetComp<CompQuality>()?.SetQuality((QualityCategory)Rand.RangeInclusive((int)QualityCategory.Normal, (int)QualityCategory.Excellent),
                ArtGenerationContext.Outsider);
            return weapon;
        }

        // 2026-12-24 사용자 결정: 고유 무기(Odyssey)와 저격총은 지급하지 않음. 다른 모드의 저격총은 태그나 이름으로 거릅니다.
        private static bool IsExcluded(ThingDef def)
        {
            return def.HasComp(typeof(CompUniqueWeapon))
                || def.defName.IndexOf("Sniper", System.StringComparison.OrdinalIgnoreCase) >= 0
                || (def.weaponTags != null && def.weaponTags.Contains("SniperRifle"));
        }

        // 바닥의 무기가 없어졌을 때 쓰는 나무 철퇴(사용자 지정 대체 무기).
        public static Thing MakeWoodenMace()
        {
            ThingDef mace = DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_Mace");
            return mace == null ? null : ThingMaker.MakeThing(mace, ThingDefOf.WoodLog);
        }
    }

    // 의식 자리에서 술사는 의식, 나머지는 호위. 술사가 맞거나 쓰러지면, 또는 의식이 모두 끝나면 전체 돌격.
    public class LordJob_DuplicatorRitual : LordJob
    {
        public const string DoneMemo = "FrontierRaids_DuplicationDone";

        public IntVec3 spot;
        public List<Pawn> duplicators = new List<Pawn>();
        public List<IntVec3> cells = new List<IntVec3>();

        public LordJob_DuplicatorRitual()
        {
        }

        public LordJob_DuplicatorRitual(IntVec3 spot, List<Pawn> duplicators, List<IntVec3> cells)
        {
            this.spot = spot;
            this.duplicators = duplicators;
            this.cells = cells;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_DuplicatorRitual ritual = new LordToil_DuplicatorRitual();
            graph.AddToil(ritual);
            graph.StartingToil = ritual;
            LordToil_AssaultColony assault = new LordToil_AssaultColony();
            graph.AddToil(assault);

            Transition toAssault = new Transition(ritual, assault);
            toAssault.AddTrigger(new Trigger_DuplicatorHit(this));
            toAssault.AddTrigger(new Trigger_Memo(DoneMemo));
            toAssault.AddPreAction(new TransitionAction_Custom(() => Messages.Message("FrontierRaids_DuplicatorAssault".Translate(),
                new TargetInfo(spot, lord.Map), MessageTypeDefOf.ThreatBig)));
            toAssault.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(toAssault);
            return graph;
        }

        public IntVec3 CellOf(Pawn pawn)
        {
            int index = duplicators.IndexOf(pawn);
            return index >= 0 && index < cells.Count ? cells[index] : spot;
        }

        public void SetCell(Pawn pawn, IntVec3 cell)
        {
            int index = duplicators.IndexOf(pawn);
            if (index >= 0 && index < cells.Count)
            {
                cells[index] = cell;
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref spot, "spot");
            Scribe_Collections.Look(ref duplicators, "duplicators", LookMode.Reference);
            Scribe_Collections.Look(ref cells, "cells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                duplicators = duplicators ?? new List<Pawn>(); // 순서가 cells와 짝이라 null도 지우지 않음
                cells = cells ?? new List<IntVec3>();
            }
        }
    }

    public class LordToil_DuplicatorRitual : LordToil
    {
        private static DutyDef GuardDuty => DefDatabase<DutyDef>.GetNamed("FrontierRaids_GuardDuplicators");

        private LordJob_DuplicatorRitual Job => (LordJob_DuplicatorRitual)lord.LordJob;

        public override IntVec3 FlagLoc => Job.spot;

        // 2026-12-24 저장 파일 "test" 확인: 처음 만들어진 돌격 무리가 들어오자마자 포탑 공격을 지시하고, 그 작업은 적이 근처에
        // 있어야만 만료되어 무리를 바꾼 뒤에도 계속 걸어갔음. → 이전 무리가 준 작업을 바로 끝냅니다.
        public static void EndOldJobs(Lord lord)
        {
            foreach (Pawn pawn in lord.ownedPawns.ToList())
            {
                Job job = pawn.CurJob;
                if (pawn.Spawned && !pawn.Downed && job?.lord != null && job.lord != lord)
                {
                    pawn.mindState.enemyTarget = null;
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
        }

        // 이미 진행 중이던 저장 파일도 고쳐지도록 가끔 다시 확인합니다.
        public override void LordToilTick()
        {
            base.LordToilTick();
            if (Find.TickManager.TicksGame % 60 == 0)
            {
                EndOldJobs(lord);
            }
        }

        public override void UpdateAllDuties()
        {
            LordJob_DuplicatorRitual job = Job;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn?.mindState == null)
                {
                    continue;
                }

                if (job.duplicators.Contains(pawn))
                {
                    IntVec3 cell = job.CellOf(pawn);
                    // Invoke(가만히 서서 의식)는 정확히 그 칸에 있어야 하므로, 그 전에는 이동합니다.
                    pawn.mindState.duty = pawn.Position == cell
                        ? new PawnDuty(DutyDefOf.Invoke, cell, cell)
                        : new PawnDuty(DutyDefOf.Goto, cell);
                }
                else
                {
                    pawn.mindState.duty = new PawnDuty(GuardDuty, job.spot, 8f);
                }
            }
        }
    }

    // 복제술사가 맞거나, 쓰러지거나, 붙잡혔을 때.
    public class Trigger_DuplicatorHit : Trigger
    {
        private readonly LordJob_DuplicatorRitual job;

        public Trigger_DuplicatorHit(LordJob_DuplicatorRitual job)
        {
            this.job = job;
        }

        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            switch (signal.type)
            {
                case TriggerSignalType.PawnDamaged:
                    return IsDuplicator(signal.Pawn) && signal.dinfo.Def != null && signal.dinfo.Def.ExternalViolenceFor(signal.Pawn);
                case TriggerSignalType.PawnLost:
                case TriggerSignalType.PawnArrestAttempted:
                    return IsDuplicator(signal.Pawn);
                default:
                    return false;
            }
        }

        private bool IsDuplicator(Pawn pawn) => pawn != null && job.duplicators.Contains(pawn);
    }
}
