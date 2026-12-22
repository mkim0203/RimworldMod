using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 2026-12-21 사용자 결정: 모드 설정 "도망간 습격자의 특수 효과 유지"(기본 켬).
    // 게임은 살아서 도망간 습격자를 월드 폰으로 보관했다가 다음 습격에 다시 데려옵니다(장비는 다시 입히지만 몸·능력은 그대로).
    // 옵션을 끄면, 이 모드 습격이 몸·정신에 붙인 효과를 그 폰이 월드로 갈 때 지웁니다.
    //   - 헤디프: 급속 재생(12), 메크링크(15, 원래 없던 경우), 사망 시 산성화 장치(1, 15)
    //   - 능력: 전문가 능력(2, 3, 역할이 없어 직접 준 경우), 생명의 먼지(4, 일반 습격자에게 준 경우)
    //   - 유전자: 생귀오파지 유전자(13), 불꽃·산성 분사 유전자(14)
    //   - 이념 역할: 전문가 역할(2, 3)
    //   - 이념: 전문가용 이념 → 원래 이념(2, 3, 세력 이념에 역할이 없던 경우)
    //   - 표시 종족: 생귀오파지 → 원래 임프(13)
    // 무기·배낭·소지품(1, 5, 16, 17)은 게임이 다시 데려올 때 장비를 새로 입혀서 따로 정리하지 않습니다.
    public enum RaidEffectKind
    {
        Hediff,
        Ability,
        Gene,
        Role,
        Xenotype, // defName = 되돌릴 원래 제노타입
        Ideo // defName = 되돌릴 원래 이념의 id
    }

    public class RaidEffectRecord : IExposable
    {
        public int pawnId;
        public RaidEffectKind kind;
        public string defName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref pawnId, "pawnId");
            Scribe_Values.Look(ref kind, "kind");
            Scribe_Values.Look(ref defName, "defName");
        }
    }

    public class GameComponent_RaidEffects : GameComponent
    {
        private List<RaidEffectRecord> records = new List<RaidEffectRecord>();

        public GameComponent_RaidEffects(Game game)
        {
        }

        public static GameComponent_RaidEffects Instance => Current.Game?.GetComponent<GameComponent_RaidEffects>();

        public static void Record(Pawn pawn, RaidEffectKind kind, Def def)
        {
            GameComponent_RaidEffects comp = Instance;
            if (comp == null || pawn == null || def == null)
            {
                return;
            }

            if (!comp.records.Any(r => r.pawnId == pawn.thingIDNumber && r.kind == kind && r.defName == def.defName))
            {
                comp.records.Add(new RaidEffectRecord { pawnId = pawn.thingIDNumber, kind = kind, defName = def.defName });
            }
        }

        // 이념은 Def가 아니라서 id로 기록합니다. 이미 기록이 있으면 처음 이념을 유지합니다.
        public static void RecordIdeo(Pawn pawn, Ideo original)
        {
            GameComponent_RaidEffects comp = Instance;
            if (comp == null || pawn == null || original == null
                || comp.records.Any(r => r.pawnId == pawn.thingIDNumber && r.kind == RaidEffectKind.Ideo))
            {
                return;
            }

            comp.records.Add(new RaidEffectRecord { pawnId = pawn.thingIDNumber, kind = RaidEffectKind.Ideo, defName = original.id.ToString() });
        }

        // 옵션이 꺼져 있을 때, 월드로 가는 (플레이어 소속이 아닌) 살아 있는 폰의 기록된 효과를 지웁니다.
        public static void CleanIfNeeded(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || FrontierRaidsMod.Settings == null || FrontierRaidsMod.Settings.keepFledRaiderEffects
                || pawn.Faction == Faction.OfPlayer || pawn.IsPrisonerOfColony)
            {
                return;
            }

            // 기록이 없던 이전 버전 세이브용: 급속 재생은 게임 원본에서 변이체에만 붙으므로 기록 없이도 지웁니다.
            Patch_WorldPawns_AddPawn.RemoveRegeneration(pawn);

            GameComponent_RaidEffects comp = Instance;
            if (comp == null)
            {
                return;
            }

            // 이념은 마지막에 되돌립니다(역할을 먼저 회수해야 하므로).
            List<RaidEffectRecord> mine = comp.records.Where(r => r.pawnId == pawn.thingIDNumber)
                .OrderBy(r => r.kind == RaidEffectKind.Ideo ? 1 : 0).ToList();
            foreach (RaidEffectRecord record in mine)
            {
                Remove(pawn, record);
                comp.records.Remove(record);
            }
        }

        private static void Remove(Pawn pawn, RaidEffectRecord record)
        {
            switch (record.kind)
            {
                case RaidEffectKind.Hediff:
                    HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(record.defName);
                    Hediff hediff = hediffDef != null ? pawn.health?.hediffSet?.GetFirstHediffOfDef(hediffDef) : null;
                    if (hediff != null)
                    {
                        pawn.health.RemoveHediff(hediff);
                    }

                    break;
                case RaidEffectKind.Ability:
                    AbilityDef abilityDef = DefDatabase<AbilityDef>.GetNamedSilentFail(record.defName);
                    if (abilityDef != null && pawn.abilities?.GetAbility(abilityDef, true) != null)
                    {
                        pawn.abilities.RemoveAbility(abilityDef);
                    }

                    break;
                case RaidEffectKind.Gene:
                    GeneDef geneDef = DefDatabase<GeneDef>.GetNamedSilentFail(record.defName);
                    Gene gene = geneDef != null ? pawn.genes?.GetGene(geneDef) : null;
                    if (gene != null)
                    {
                        pawn.genes.RemoveGene(gene);
                    }

                    break;
                case RaidEffectKind.Role:
                    if (ModsConfig.IdeologyActive && pawn.Ideo?.GetRole(pawn) is Precept_Role role && role.def.defName == record.defName)
                    {
                        role.Unassign(pawn, false);
                    }

                    break;
                case RaidEffectKind.Ideo:
                    Ideo originalIdeo = Find.IdeoManager.IdeosListForReading.FirstOrDefault(i => i.id.ToString() == record.defName);
                    if (originalIdeo != null && pawn.ideo != null)
                    {
                        pawn.ideo.SetIdeo(originalIdeo);
                    }

                    break;
                case RaidEffectKind.Xenotype:
                    // 그 사이 다른 제노타입으로 바뀐 폰은 건드리지 않습니다.
                    XenotypeDef original = DefDatabase<XenotypeDef>.GetNamedSilentFail(record.defName);
                    if (original != null && pawn.genes?.Xenotype?.defName == "Sanguophage")
                    {
                        pawn.genes.SetXenotypeDirect(original);
                    }

                    break;
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref records, "records", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (records == null)
                {
                    records = new List<RaidEffectRecord>();
                }

                records.RemoveAll(r => r == null || r.defName == null);
            }
        }
    }
}
