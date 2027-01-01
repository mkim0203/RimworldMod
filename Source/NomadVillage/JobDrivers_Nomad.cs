using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace NomadVillage
{
    public abstract class JobDriver_Nomad : JobDriver
    {
        protected LordJob_NomadVillage Camp => NomadUtility.JobOf(pawn);

        // 무리가 머무는 상태가 끝나면(떠남·반격) 하던 일도 끝냅니다.
        protected void FailIfNotCamping()
        {
            this.FailOn(() => Camp?.Camping != true);
        }

        protected static Toil Work(int ticks, TargetIndex face)
        {
            return Toils_General.Wait(ticks, face).WithProgressBarToilDelay(face);
        }

        // 일하는 동안 가축이 돌아다니지 않게 세워 둡니다.
        protected Toil HoldStill(TargetIndex animal, int ticks)
        {
            return Toils_General.Do(() =>
            {
                if (job.GetTarget(animal).Thing is Pawn p && !p.Downed && p.Awake())
                {
                    PawnUtility.ForceWait(p, ticks, pawn, true);
                }
            });
        }
    }

    // A = 짐을 실은 가축. 나무를 짐 자리에 내립니다.
    public class JobDriver_NomadUnload : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return HoldStill(TargetIndex.A, 240);
            yield return Work(240, TargetIndex.A);
            yield return Toils_General.Do(() => Camp.DropWood(TargetPawnA));
        }
    }

    // A = 지난번 짐을 실은 가축. 물건을 꺼내 들면 JobGiver_NomadGather가 창고로 옮기게 합니다.
    public class JobDriver_NomadTakeCargo : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return HoldStill(TargetIndex.A, 180);
            yield return Work(180, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                foreach (Thing goods in TargetPawnA.inventory.innerContainer.Where(NomadUtility.IsGoods).ToList())
                {
                    TargetPawnA.inventory.innerContainer.TryTransferToContainer(goods, pawn.inventory.innerContainer, true);
                }
            });
        }
    }

    // A = 가축. 젖을 짜거나 털을 깎아 소지품에 넣습니다.
    public class JobDriver_NomadTendHerd : JobDriver_Nomad
    {
        private const int WorkTicks = 500;
        private static readonly MethodInfo ResourceDef = AccessTools.PropertyGetter(typeof(CompHasGatherableBodyResource), "ResourceDef");
        private static readonly MethodInfo ResourceAmount = AccessTools.PropertyGetter(typeof(CompHasGatherableBodyResource), "ResourceAmount");
        private static readonly AccessTools.FieldRef<CompHasGatherableBodyResource, float> Fullness =
            AccessTools.FieldRefAccess<CompHasGatherableBodyResource, float>("fullness");

        public static CompHasGatherableBodyResource FullComp(Pawn animal)
        {
            return animal.AllComps.OfType<CompHasGatherableBodyResource>().FirstOrDefault(c => c.ActiveAndFull);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return HoldStill(TargetIndex.A, WorkTicks);
            yield return Work(WorkTicks, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                CompHasGatherableBodyResource comp = FullComp(TargetPawnA);
                if (comp == null)
                {
                    return;
                }

                // 게임 기본 방식은 바닥에 떨어뜨려 정착민이 가져갈 수 있으므로 직접 챙깁니다.
                ThingDef def = (ThingDef)ResourceDef.Invoke(comp, null);
                int left = GenMath.RoundRandom((int)ResourceAmount.Invoke(comp, null) * comp.Fullness);
                Fullness(comp) = 0f;
                while (left > 0)
                {
                    Thing product = ThingMaker.MakeThing(def);
                    product.stackCount = Mathf.Min(left, def.stackLimit);
                    left -= product.stackCount;
                    pawn.inventory.innerContainer.TryAdd(product);
                }
            });
        }
    }

    // A = 지금 벨 풀(대기열에 나머지), B = 건초를 말리는 짐 자리. 풀을 모아 와 건초로 만듭니다.
    public class JobDriver_NomadMakeHay : JobDriver_Nomad
    {
        private const int HayPerGrass = 4;
        private int cut;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true; // 풀은 하나씩 예약합니다.
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cut, "cut");
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            Toil process = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            Toil pick = Toils_General.Do(() =>
            {
                while (job.targetQueueA != null && job.targetQueueA.Count > 0)
                {
                    LocalTargetInfo next = job.targetQueueA[0];
                    job.targetQueueA.RemoveAt(0);
                    if (next.Thing?.Spawned == true && pawn.CanReserveAndReach(next, PathEndMode.Touch, Danger.Some))
                    {
                        job.SetTarget(TargetIndex.A, next);
                        pawn.Reserve(next, job);
                        return;
                    }
                }

                if (cut == 0)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                JumpToToil(process);
            });
            yield return pick;
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch).JumpIfDespawnedOrNull(TargetIndex.A, pick);
            yield return Work(60, TargetIndex.A).JumpIfDespawnedOrNull(TargetIndex.A, pick);
            yield return Toils_General.Do(() =>
            {
                TargetThingA.Destroy();
                cut++;
            });
            yield return Toils_Jump.Jump(pick);
            yield return process;
            yield return Work(400, TargetIndex.B);
            yield return Toils_General.Do(() =>
            {
                Thing hay = ThingMaker.MakeThing(ThingDefOf.Hay);
                hay.stackCount = cut * HayPerGrass;
                pawn.inventory.innerContainer.TryAdd(hay);
            });
        }
    }

    // A = 야생 동물, B = 창고의 건초. 건초를 먹여 길들입니다.
    public class JobDriver_NomadTame : JobDriver_Nomad
    {
        private const int TameTicks = 400;

        // 야생성이 낮을수록 잘 길들여집니다.
        private static readonly SimpleCurve WildnessFactor = new SimpleCurve { new CurvePoint(0f, 3f), new CurvePoint(0.5f, 1.5f), new CurvePoint(0.8f, 0.7f) };

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            bool small = TargetPawnA != null && NomadUtility.IsSmall(TargetPawnA);
            AddFinishAction(_ => Camp?.Notify_TameTried(small));
            this.FailOn(() => !(TargetA.Thing is Pawn p) || !p.Spawned || p.Dead || p.Faction != null || p.InMentalState);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_General.Do(() =>
            {
                Thing hay = TargetThingB;
                pawn.inventory.innerContainer.TryAdd(hay.SplitOff(Mathf.Min(hay.stackCount, LordJob_NomadVillage.HayFor(small))));
            });
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return HoldStill(TargetIndex.A, TameTicks);
            yield return Work(TameTicks, TargetIndex.A);
            yield return Toils_General.Do(TryTame);
        }

        private void TryTame()
        {
            Pawn animal = TargetPawnA;
            Thing hay = pawn.inventory.innerContainer.FirstOrDefault(t => t.def == ThingDefOf.Hay);
            if (hay == null)
            {
                return;
            }

            bool small = NomadUtility.IsSmall(animal);
            Thing fed = hay.SplitOff(Mathf.Min(hay.stackCount, LordJob_NomadVillage.HayFor(small)));
            if (animal.needs?.food != null)
            {
                animal.needs.food.CurLevel += fed.GetStatValue(StatDefOf.Nutrition) * fed.stackCount;
            }

            fed.Destroy();
            float chance = Mathf.Clamp(pawn.GetStatValue(StatDefOf.TameAnimalChance) * WildnessFactor.Evaluate(animal.GetStatValue(StatDefOf.Wildness)), 0.1f, 0.9f);
            if (!Rand.Chance(chance))
            {
                MoteMaker.ThrowText((pawn.DrawPos + animal.DrawPos) / 2f, Map, "TextMote_TameFail".Translate(chance.ToStringPercent()), 8f);
                return;
            }

            LordJob_NomadVillage camp = Camp;
            MoteMaker.ThrowText((pawn.DrawPos + animal.DrawPos) / 2f, Map, "TextMote_TameSuccess".Translate(), 8f);
            animal.SetFaction(pawn.Faction, pawn);
            animal.jobs?.StopAll();
            if (small)
            {
                camp.AddCatch(animal); // 무리에 넣기 전에 표시해 가축 수에 세지 않습니다.
            }

            if (animal.GetLord() == null)
            {
                camp.lord.AddPawn(animal);
            }

            if (!small)
            {
                camp.AddToGroup(animal);
            }
        }
    }

    // A = 도축할 가축. 사체는 JobDriver_NomadButcher가 고기와 가죽으로 만듭니다.
    public class JobDriver_NomadSlaughter : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return HoldStill(TargetIndex.A, 180);
            yield return Work(180, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Pawn animal = TargetPawnA;
                Village village = Camp.Village;
                ExecutionUtility.DoExecutionByCut(pawn, animal);
                if (animal.Corpse?.Spawned == true)
                {
                    village.Keep(animal.Corpse);
                }
            });
        }
    }

    // A = 지을 칸, B = 나무 더미. 침낭 자리면 B = 가죽 더미.
    public class JobDriver_NomadBuild : JobDriver_Nomad
    {
        private bool kept; // 유목민이 챙겨 둔 재료인지

        public override void Notify_Starting()
        {
            base.Notify_Starting();
            kept = Camp?.Village.IsKept(TargetThingB) == true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref kept, "kept");
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed) && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            AddFinishAction(_ => DropMaterial());
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, false, true);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Work(240, TargetIndex.A).WithEffect(() => EffecterDefOf.ConstructDirt, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried == null || carried.stackCount < job.count)
                {
                    return;
                }

                if (carried.def.IsLeather)
                {
                    if (Camp.NeedsBed(TargetA.Cell))
                    {
                        ThingDef leather = carried.def;
                        pawn.carryTracker.DestroyCarriedThing();
                        Camp.MakeBed(TargetA.Cell, leather);
                    }

                    return;
                }

                PlanItem item = Camp.Village.plan.FirstOrDefault(p => !p.done && p.cell == TargetA.Cell);
                if (item != null && Camp.SpotFree(item.def, item.cell)) // 그사이 플레이어가 지은 것을 밀어내지 않습니다.
                {
                    pawn.carryTracker.DestroyCarriedThing();
                    Camp.FinishItem(item);
                }
            });
        }

        // 도중에 멈추면 들고 있던 재료를 다시 쓸 수 있게 금지 상태로 내려놓습니다.
        private void DropMaterial()
        {
            if (pawn.Spawned && pawn.carryTracker?.CarriedThing != null
                && pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out Thing dropped) && kept)
            {
                pawn.Map.GetComponent<MapComponent_NomadVillage>()?.village?.Keep(dropped);
            }
        }
    }

    // A = 울타리 안의 나무.
    public class JobDriver_NomadCutTree : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Work(500, TargetIndex.A).WithEffect(() => EffecterDefOf.Harvest_Plant, TargetIndex.A)
                .PlaySustainerOrSound(() => TargetThingA?.def.plant?.soundHarvesting);
            yield return Toils_General.Do(() => Camp.CutTree((Plant)TargetThingA));
        }
    }

    // A = 집 안의 오물이나 풀.
    public class JobDriver_NomadClean : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Work(60 * ((TargetThingA as Filth)?.thickness ?? 1), TargetIndex.A).WithEffect(() => EffecterDefOf.Clean, TargetIndex.A);
            yield return Toils_General.Do(() => TargetThingA.Destroy());
        }
    }

    // A = 침낭 자리, B = 침낭을 가진 가축·사람 또는 바닥의 침낭(이미 들고 있으면 없음).
    public class JobDriver_NomadPlaceBed : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            if (TargetB.IsValid && TargetB.HasThing)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.B);
                yield return Work(120, TargetIndex.B).FailOnDespawnedOrNull(TargetIndex.B);
                yield return Toils_General.Do(TakeBed);
            }

            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Work(300, TargetIndex.A);
            yield return Toils_General.Do(() => Camp.PlaceBed(pawn, TargetA.Cell));
        }

        private void TakeBed()
        {
            bool taken;
            if (TargetThingB is Pawn holder)
            {
                Thing packed = LordJob_NomadVillage.PackedBedIn(holder);
                taken = packed != null && holder.inventory.innerContainer.TryTransferToContainer(packed, pawn.inventory.innerContainer, false);
            }
            else
            {
                Thing packed = TargetThingB;
                packed.DeSpawn();
                taken = pawn.inventory.innerContainer.TryAdd(packed, false);
            }

            if (!taken)
            {
                EndJobWith(JobCondition.Incompletable);
            }
        }
    }

    // A = 챙길 침낭이나 창고의 물건(없으면 이미 든 것만 실음), B = 짐을 실을 가축(없으면 직접 듦).
    public class JobDriver_NomadPack : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return !TargetA.HasThing || pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            if (TargetA.HasThing)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.A);
                yield return Work(Camp?.Rushed == true ? 90 : 200, TargetIndex.A).FailOnDespawnedOrNull(TargetIndex.A);
                yield return Toils_General.Do(() =>
                {
                    Thing thing = TargetThingA;
                    pawn.inventory.innerContainer.TryAdd(thing is Building ? thing.MakeMinified() : thing.SplitOff(thing.stackCount), !(thing is Building));
                });
            }

            if (TargetB.HasThing)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.B);
                yield return HoldStill(TargetIndex.B, 60);
                yield return Work(60, TargetIndex.B).FailOnDespawnedOrNull(TargetIndex.B);
                yield return Toils_General.Do(() => LordJob_NomadVillage.LoadOnto(pawn, TargetPawnB));
            }
        }
    }

    // A = 야생 식물.
    public class JobDriver_NomadForage : JobDriver_Nomad
    {
        private const int BushYield = 12;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Work(300, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Plant plant = (Plant)TargetThingA;
                if (NomadUtility.IsForageBush(plant, 0.5f))
                {
                    Thing found = ThingMaker.MakeThing(NomadDefOf.RawBerries);
                    found.stackCount = BushYield;
                    pawn.inventory.innerContainer.TryAdd(found);
                    plant.Destroy();
                    return;
                }

                if (!plant.HarvestableNow)
                {
                    return;
                }

                int count = plant.YieldNow();
                if (count > 0)
                {
                    Thing food = ThingMaker.MakeThing(plant.def.plant.harvestedThingDef);
                    food.stackCount = count;
                    pawn.inventory.innerContainer.TryAdd(food);
                }

                plant.PlantCollected(pawn, PlantDestructionMode.Cut);
            });
        }
    }

    // A = 사냥감, B = 사체, C = 사격 위치, 나중에는 내려놓을 자리. 사냥감을 마을로 가져옵니다(도축은 JobDriver_NomadButcher).
    public class JobDriver_NomadHunt : JobDriver_Nomad
    {
        private const int MaxHuntTicks = 7500;
        private int huntStartTick = -1;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            // 동료를 공격한 동물은 여럿이 함께 공격하므로 예약하지 않습니다.
            return TargetPawnA == Camp?.Beast || pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref huntStartTick, "huntStartTick", -1);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            AddFinishAction(_ => DropGame(pawn.Position));
            Toil collect = Toils_General.Label();
            yield return Toils_General.Do(() => huntStartTick = Find.TickManager.TicksGame);

            if (pawn.equipment?.Primary?.def.IsRangedWeapon == true)
            {
                yield return Toils_Combat.TrySetJobToUseAttackVerb(TargetIndex.A);
                Toil position = Toils_Combat.GotoCastPosition(TargetIndex.A, TargetIndex.C, true, 0.95f)
                    .JumpIfDespawnedOrNull(TargetIndex.A, collect).FailOn(TooLong);
                yield return position;
                yield return Toils_Combat.CastVerb(TargetIndex.A, false).JumpIfDespawnedOrNull(TargetIndex.A, collect).FailOn(TooLong);
                yield return Toils_Jump.JumpIfTargetDespawnedOrNull(TargetIndex.A, collect);
                yield return Toils_Jump.Jump(position);
            }
            else
            {
                yield return Toils_Combat.FollowAndMeleeAttack(TargetIndex.A, () => pawn.meleeVerbs.TryMeleeAttack(TargetThingA))
                    .JumpIfDespawnedOrNull(TargetIndex.A, collect).FailOn(TooLong);
            }

            yield return collect;
            yield return Toils_General.Do(() =>
            {
                Corpse corpse = (TargetA.Thing as Pawn)?.Corpse;
                if (corpse == null || !corpse.Spawned || !pawn.CanReserveAndReach(corpse, PathEndMode.Touch, Danger.Some))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                // 이미 부패했으면 쓸 수 없으므로 그 자리에 둡니다.
                if (corpse.GetRotStage() != RotStage.Fresh)
                {
                    EndJobWith(JobCondition.Succeeded);
                    return;
                }

                corpse.SetForbidden(true, false);
                job.SetTarget(TargetIndex.B, corpse);
                job.SetTarget(TargetIndex.C, CellFinder.RandomClosewalkCellNear(Camp.Yard, Map, 4, c => !Camp.Village.Contains(c)));
                job.count = 1;
                pawn.Reserve(corpse, job);
            });
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.B).FailOn(GameRotted);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return Toils_Goto.GotoCell(TargetIndex.C, PathEndMode.Touch).FailOn(GameRotted);
            yield return Toils_General.Do(() => DropGame(TargetC.Cell));
        }

        private void DropGame(IntVec3 cell)
        {
            if (pawn.Spawned && pawn.carryTracker?.CarriedThing is Corpse
                && pawn.carryTracker.TryDropCarriedThing(cell, ThingPlaceMode.Near, out Thing dropped) && dropped.GetRotStage() == RotStage.Fresh)
            {
                Village village = pawn.Map.GetComponent<MapComponent_NomadVillage>()?.village;
                dropped.SetForbidden(false, false);
                village?.Keep(dropped); // 떠날 때 금지가 풀립니다.
            }
        }

        // 가지러 가거나 나르는 사이에 부패하면 그만둡니다. 정착민이 치울 수 있게 금지도 풉니다.
        private bool GameRotted()
        {
            if (!(TargetB.Thing is Corpse corpse) || corpse.GetRotStage() == RotStage.Fresh)
            {
                return false;
            }

            if (corpse.Spawned)
            {
                corpse.SetForbidden(false, false);
            }

            return true;
        }

        private bool TooLong()
        {
            return Find.TickManager.TicksGame > huntStartTick + MaxHuntTicks;
        }
    }

    // A = 바닥에 있는 음식. job.count개(0이면 전부)를 소지품에 넣습니다.
    public class JobDriver_NomadPickUp : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return job.count > 0
                ? pawn.Reserve(TargetA, job, JobGiver_NomadEat.PantrySharers, Mathf.Min(job.count, TargetThingA.stackCount), null, errorOnFailed)
                : pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_General.Wait(30, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Thing food = TargetThingA;
                pawn.inventory.innerContainer.TryAdd(food.SplitOff(job.count > 0 ? Mathf.Min(job.count, food.stackCount) : food.stackCount));
            });
        }
    }

    // A = 창고 바닥. 가진 물건을 모두 내려놓습니다.
    public class JobDriver_NomadStore : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(60, TargetIndex.A);
            yield return Toils_General.Do(() => Camp.StoreAll(pawn));
        }
    }

    // A = 마을로 가져온 사냥감.
    public class JobDriver_NomadButcher : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Work(700, TargetIndex.A).WithEffect(() => DefDatabase<EffecterDef>.GetNamed("ButcherFlesh"), TargetIndex.A)
                .PlaySustainerOrSound(() => DefDatabase<SoundDef>.GetNamed("Recipe_ButcherCorpseFlesh"));
            yield return Toils_General.Do(() =>
            {
                Corpse corpse = (Corpse)TargetThingA;
                IntVec3 cell = corpse.Position;
                foreach (Thing product in corpse.InnerPawn.ButcherProducts(pawn, 1f).ToList())
                {
                    // 고기와 가죽은 챙겨서 창고로 옮깁니다.
                    if (!pawn.inventory.innerContainer.TryAdd(product))
                    {
                        GenPlace.TryPlaceThing(product, cell, Map, ThingPlaceMode.Near);
                    }
                }

                if (!corpse.Destroyed)
                {
                    corpse.Destroy();
                }
            });
        }
    }

    // A = 모닥불, B = 창고에 둔 재료의 칸(없으면 모닥불 칸). 재료가 넉넉하면 4개, 모자라면 1개씩 간단한 식사를 만듭니다.
    public class JobDriver_NomadCook : JobDriver_Nomad
    {
        public const float NutritionPerMeal = 0.5f;
        public const float CookedGain = 1.8f; // 재료 0.5가 영양 0.9인 식사가 됩니다(게임과 같은 비율).
        private const int BatchMeals = 4;
        private const int TicksPerMeal = 300;

        protected virtual ThingDef Product => ThingDefOf.MealSimple;
        protected virtual int CountPerMeal => 1;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Do(TakeIngredients);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil work = Work(TicksPerMeal, TargetIndex.A).WithEffect(() => DefDatabase<EffecterDef>.GetNamed("Cook"), TargetIndex.A)
                .PlaySustainerOrSound(() => DefDatabase<SoundDef>.GetNamed("Recipe_CookMeal"));
            yield return work;
            yield return Toils_General.Do(() => job.count--);
            yield return Toils_Jump.JumpIf(work, () => job.count > 0);
            yield return Toils_General.Do(Cook);
        }

        private static int MealsFrom(float nutrition)
        {
            return nutrition >= BatchMeals * NutritionPerMeal - 0.001f ? BatchMeals : nutrition >= NutritionPerMeal - 0.001f ? 1 : 0;
        }

        // 만들 개수를 정하고, 자기가 가진 재료로 모자란 만큼만 창고에서 챙깁니다.
        private void TakeIngredients()
        {
            float own = NomadUtility.Nutrition(pawn, NomadUtility.IsRaw);
            int meals = MealsFrom(own + Camp.PantryNutrition(pawn, NomadUtility.IsRaw));
            if (meals == 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            job.count = meals;
            Use(Camp.Pantry(pawn).Where(NomadUtility.IsRaw).ToList(), meals * NutritionPerMeal - own, t => pawn.inventory.innerContainer.TryAdd(t));
        }

        private void Cook()
        {
            int meals = MealsFrom(NomadUtility.Nutrition(pawn, NomadUtility.IsRaw));
            if (meals == 0)
            {
                return;
            }

            Use(pawn.inventory.innerContainer.Where(NomadUtility.IsRaw).ToList(), meals * NutritionPerMeal, t => t.Destroy());
            Thing made = ThingMaker.MakeThing(Product);
            made.stackCount = meals * CountPerMeal;
            pawn.inventory.innerContainer.TryAdd(made); // 혼자 먹을 것을 남기고 나머지는 창고에 둡니다.
        }

        // 필요한 영양만큼 음식을 덜어 냅니다.
        private static void Use(List<Thing> foods, float needed, System.Action<Thing> use)
        {
            foreach (Thing food in foods)
            {
                if (needed <= 0.001f)
                {
                    return;
                }

                float each = food.GetStatValue(StatDefOf.Nutrition);
                int count = Mathf.Min(food.stackCount, Mathf.CeilToInt(needed / each - 0.001f));
                needed -= count * each;
                use(food.SplitOff(count));
            }
        }
    }

    // 남는 재료로 페미컨을 만듭니다. 만드는 방법은 요리와 같습니다.
    public class JobDriver_NomadPreserve : JobDriver_NomadCook
    {
        protected override ThingDef Product => ThingDefOf.Pemmican;
        protected override int CountPerMeal => 18; // 식사 하나와 같은 영양
    }
}
