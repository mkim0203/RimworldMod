using System.Collections.Generic;
using System.Linq;
using Verse;

namespace FrontierRaids
{
    // 습격 폰에게 나중에 해야 할 일(등장 직후 아이템 사용 등)을 맵 틱마다 처리합니다. 세이브에 저장됩니다.
    public class MapComponent_FrontierRaids : MapComponent
    {
        private List<FrontierRaidPawnTask> tasks = new List<FrontierRaidPawnTask>();

        public MapComponent_FrontierRaids(Map map) : base(map)
        {
        }

        public IEnumerable<FrontierRaidPawnTask> Tasks => tasks; // 습격 17: 공성 로드 찾기용

        // 습격 16: 습격이 지정한 귀족(아이콘 표시 대상). 폰 참조 대신 ID로 저장해 세이브 경고를 피합니다.
        private List<int> nobleIds = new List<int>();

        public void MarkNoble(Pawn pawn)
        {
            if (pawn != null && !nobleIds.Contains(pawn.thingIDNumber))
            {
                nobleIds.Add(pawn.thingIDNumber);
            }
        }

        public bool IsMarkedNoble(Pawn pawn) => pawn != null && nobleIds.Contains(pawn.thingIDNumber);

        // 습격 22: 복제술사(아이콘 표시 대상). 돌격 중에도 보이도록 의식 작업과 따로 ID로 저장합니다.
        private List<int> duplicatorIds = new List<int>();

        public void MarkDuplicator(Pawn pawn)
        {
            if (pawn != null && !duplicatorIds.Contains(pawn.thingIDNumber))
            {
                duplicatorIds.Add(pawn.thingIDNumber);
            }
        }

        public bool IsMarkedDuplicator(Pawn pawn) => pawn != null && duplicatorIds.Contains(pawn.thingIDNumber);

        public void AddTask(FrontierRaidPawnTask task)
        {
            task.createdTick = Find.TickManager.TicksGame;
            tasks.Add(task);
        }

        // 맵을 불러올 때, 이전 버전에서 만들어져 장단점이 비어 있는 크립조이너 습격자를 고칩니다(습격 4 오류 수정).
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            int repaired = 0;
            foreach (Pawn pawn in map.mapPawns.AllPawns)
            {
                if (CreepjoinerRaiderUtility.NeedsRepair(pawn))
                {
                    CreepjoinerRaiderUtility.Prepare(pawn);
                    repaired++;
                }
            }

            foreach (Pawn pawn in Find.WorldPawns.AllPawnsAlive)
            {
                if (CreepjoinerRaiderUtility.NeedsRepair(pawn))
                {
                    CreepjoinerRaiderUtility.Prepare(pawn);
                    repaired++;
                }
            }

            if (repaired > 0)
            {
                Log.Message("[FrontierRaids] Repaired " + repaired + " creepjoiner raider(s).");
            }

            // 습격 12 오류 수정: 부위가 null인 '부위 없음' 상태를 지웁니다(Patch_Pawn_HealthTracker_AddHediff 참고).
            int brokenHediffs = 0;
            foreach (Pawn pawn in map.mapPawns.AllPawns)
            {
                brokenHediffs += Patch_Pawn_HealthTracker_AddHediff.RemoveBrokenMissingParts(pawn);
            }

            foreach (Pawn pawn in Find.WorldPawns.AllPawnsAlive)
            {
                brokenHediffs += Patch_Pawn_HealthTracker_AddHediff.RemoveBrokenMissingParts(pawn);
            }

            // "도망간 습격자의 특수 효과 유지"가 꺼져 있으면, 이미 월드에 있는 폰의 모드 효과도 정리합니다(Patch_WorldPawns_AddPawn 참고).
            if (FrontierRaidsMod.Settings != null && !FrontierRaidsMod.Settings.keepFledRaiderEffects)
            {
                foreach (Pawn pawn in Find.WorldPawns.AllPawnsAlive.ToList())
                {
                    GameComponent_RaidEffects.CleanIfNeeded(pawn);
                }
            }

            if (brokenHediffs > 0)
            {
                Log.Message("[FrontierRaids] Removed " + brokenHediffs + " broken missing-part hediff(s).");
            }
        }

        public override void MapComponentTick()
        {
            if (Find.TickManager.TicksGame % SpecialistAuraUtility.IntervalTicks == 0)
            {
                SpecialistAuraUtility.Tick(map);
            }

            for (int i = tasks.Count - 1; i >= 0; i--)
            {
                FrontierRaidPawnTask task = tasks[i];
                // 죽은 폰도 Destroyed가 true(시체 안에 남음)라서, 죽은 뒤 할 일이 있는 작업은 RunAfterDeath로 계속 돌립니다.
                if (task.pawn == null || (task.pawn.Destroyed && !(task.RunAfterDeath && task.pawn.Dead)) || task.TickTask(map))
                {
                    task.Finish();
                    tasks.RemoveAt(i);
                }
            }
        }

        // 습격 2, 3: 전문가 몸 중앙에 이념 역할 아이콘을 그립니다(2026-12-20 사용자 결정, 기본 게임 UI처럼 이념 색).
        // 아이콘이 있는 습격의 DLC(Ideology 2·3, Anomaly 4·12·22, Biotech 15, Royalty 16)가 하나도 없을 때만 건너뜁니다.
        // 습격별 DLC 확인은 SpecialistIconDrawer.TryDraw가 합니다.
        public override void MapComponentUpdate()
        {
            if (Find.CurrentMap != map || (!ModsConfig.IdeologyActive && !ModsConfig.AnomalyActive
                && !ModsConfig.BiotechActive && !ModsConfig.RoyaltyActive))
            {
                return;
            }

            for (int i = 0; i < tasks.Count; i++)
            {
                (tasks[i] as RaidPawnTask_DuplicationRitual)?.DrawGlow(); // 습격 22 의식의 붉은 빛
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                SpecialistIconDrawer.TryDraw(pawns[i]);
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref tasks, "tasks", LookMode.Deep);
            Scribe_Collections.Look(ref nobleIds, "nobleIds", LookMode.Value);
            Scribe_Collections.Look(ref duplicatorIds, "duplicatorIds", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (tasks == null)
                {
                    tasks = new List<FrontierRaidPawnTask>();
                }

                if (nobleIds == null)
                {
                    nobleIds = new List<int>();
                }

                if (duplicatorIds == null)
                {
                    duplicatorIds = new List<int>();
                }

                tasks.RemoveAll(t => t == null);
            }
        }
    }

    public abstract class FrontierRaidPawnTask : IExposable
    {
        public Pawn pawn;
        public int createdTick;

        protected int TicksSinceCreated => Find.TickManager.TicksGame - createdTick;

        // true를 돌려주면 작업이 끝난 것으로 보고 목록에서 뺍니다.
        public abstract bool TickTask(Map map);

        // true면 폰이 죽은 뒤에도 TickTask를 부릅니다(습격 15: 메카니터 사망 시 메카 폭주·메크링크 제거).
        public virtual bool RunAfterDeath => false;

        public virtual void Finish()
        {
        }

        public virtual void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref createdTick, "createdTick");
        }
    }
}
