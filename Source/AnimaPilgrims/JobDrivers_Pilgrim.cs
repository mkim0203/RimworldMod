using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace AnimaPilgrims
{
    public abstract class JobDriver_Pilgrim : JobDriver
    {
        protected LordJob_AnimaPilgrims Camp => PilgrimUtility.JobOf(pawn);

        // 무리가 머무는 상태가 끝나면(떠남·반격) 하던 일도 끝냅니다.
        protected void FailIfNotCamping()
        {
            this.FailOn(() => !(Camp?.lord.CurLordToil is LordToil_PilgrimCamp || Camp?.lord.CurLordToil is LordToil_PilgrimDefend));
        }

        protected static Toil Work(int ticks, TargetIndex face)
        {
            return Toils_General.Wait(ticks, face).WithProgressBarToilDelay(face);
        }
    }

    // A = 짐 동물. 나무를 짐 자리에 내립니다.
    public class JobDriver_PilgrimUnload : JobDriver_Pilgrim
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
            yield return Work(240, TargetIndex.A);
            yield return Toils_General.Do(() => Camp.DropWood(TargetPawnA));
        }
    }

    // A = 지을 칸, B = 나무 더미.
    public class JobDriver_PilgrimBuild : JobDriver_Pilgrim
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed)
                && (!TargetB.HasThing || pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed));
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            if (!TargetB.HasThing)
            {
                // 나무가 필요 없는 일 = 옛 집에서 치울 부분.
                yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
                yield return Work(200, TargetIndex.A);
                yield return Toils_General.Do(() =>
                {
                    PlanItem old = Camp.plan.FirstOrDefault(p => p.remove && !p.done && p.cell == TargetA.Cell);
                    if (old != null)
                    {
                        Camp.FinishItem(old);
                    }
                });
                yield break;
            }

            AddFinishAction(_ => DropWoodForbidden());
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, false, true);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Work(300, TargetIndex.A).WithEffect(() => EffecterDefOf.ConstructDirt, TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                PlanItem item = Camp.plan.FirstOrDefault(p => !p.done && !p.remove && p.cell == TargetA.Cell);
                Thing carried = pawn.carryTracker.CarriedThing;
                if (item == null || carried == null || carried.def != ThingDefOf.WoodLog || carried.stackCount < job.count)
                {
                    return;
                }

                pawn.carryTracker.DestroyCarriedThing();
                Camp.FinishItem(item);
            });
        }

        // 도중에 멈추면 들고 있던 나무를 다시 자기 나무로 쓸 수 있게 금지 상태로 내려놓습니다.
        private void DropWoodForbidden()
        {
            if (pawn.Spawned && pawn.carryTracker?.CarriedThing?.def == ThingDefOf.WoodLog
                && pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out Thing dropped))
            {
                dropped.SetForbidden(true, false);
            }
        }
    }

    // A = 침낭 자리, B = 짐 동물 또는 바닥의 침낭(이미 들고 있으면 없음).
    public class JobDriver_PilgrimPlaceBed : JobDriver_Pilgrim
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
            if (TargetThingB is Pawn carrier)
            {
                MinifiedThing packed = LordJob_AnimaPilgrims.PackedBedIn(carrier);
                taken = packed != null && carrier.inventory.innerContainer.TryTransferToContainer(packed, pawn.inventory.innerContainer, false);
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

    // A = 챙길 침낭(이미 들고 있으면 없음), B = 짐 동물(없으면 직접 듦).
    public class JobDriver_PilgrimPackBed : JobDriver_Pilgrim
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
                yield return Work(240, TargetIndex.A).FailOnDespawnedOrNull(TargetIndex.A);
                yield return Toils_General.Do(() => pawn.inventory.innerContainer.TryAdd(TargetThingA.MakeMinified(), false));
            }

            if (TargetB.HasThing)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch).FailOnDespawnedOrNull(TargetIndex.B);
                yield return Work(60, TargetIndex.B).FailOnDespawnedOrNull(TargetIndex.B);
                yield return Toils_General.Do(() =>
                {
                    MinifiedThing packed = LordJob_AnimaPilgrims.PackedBedIn(pawn);
                    if (packed != null)
                    {
                        pawn.inventory.innerContainer.TryTransferToContainer(packed, TargetPawnB.inventory.innerContainer, false);
                    }
                });
            }
        }
    }

    // A = 야생 식물.
    public class JobDriver_PilgrimForage : JobDriver_Pilgrim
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
                if (PilgrimUtility.IsForageBush(plant, 0.5f))
                {
                    Thing found = ThingMaker.MakeThing(PilgrimDefOf.RawBerries);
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

    // A = 사냥감, B = 사체, C = 사격 위치, 나중에는 내려놓을 자리. 사냥감을 집 앞으로 가져옵니다(도축은 JobDriver_PilgrimButcher).
    public class JobDriver_PilgrimHunt : JobDriver_Pilgrim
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
            Toil butcher = Toils_General.Label();
            yield return Toils_General.Do(() => huntStartTick = Find.TickManager.TicksGame);

            if (pawn.equipment?.Primary?.def.IsRangedWeapon == true)
            {
                yield return Toils_Combat.TrySetJobToUseAttackVerb(TargetIndex.A);
                Toil position = Toils_Combat.GotoCastPosition(TargetIndex.A, TargetIndex.C, true, 0.95f)
                    .JumpIfDespawnedOrNull(TargetIndex.A, butcher).FailOn(TooLong);
                yield return position;
                yield return Toils_Combat.CastVerb(TargetIndex.A, false).JumpIfDespawnedOrNull(TargetIndex.A, butcher).FailOn(TooLong);
                yield return Toils_Jump.JumpIfTargetDespawnedOrNull(TargetIndex.A, butcher);
                yield return Toils_Jump.Jump(position);
            }
            else
            {
                yield return Toils_Combat.FollowAndMeleeAttack(TargetIndex.A, () => pawn.meleeVerbs.TryMeleeAttack(TargetThingA))
                    .JumpIfDespawnedOrNull(TargetIndex.A, butcher).FailOn(TooLong);
            }

            yield return butcher;
            yield return Toils_General.Do(() =>
            {
                Corpse corpse = (TargetA.Thing as Pawn)?.Corpse;
                if (corpse == null || !corpse.Spawned || !pawn.CanReserveAndReach(corpse, PathEndMode.Touch, Danger.Some))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                corpse.SetForbidden(true, false);
                job.SetTarget(TargetIndex.B, corpse);
                job.SetTarget(TargetIndex.C, CellFinder.RandomClosewalkCellNear(Camp.Yard, Map, 4, c => !Camp.house.Contains(c)));
                job.count = 1;
                pawn.Reserve(corpse, job);
            });
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return Toils_Goto.GotoCell(TargetIndex.C, PathEndMode.Touch);
            yield return Toils_General.Do(() => DropGame(TargetC.Cell));
        }

        private void DropGame(IntVec3 cell)
        {
            if (pawn.Spawned && pawn.carryTracker?.CarriedThing is Corpse
                && pawn.carryTracker.TryDropCarriedThing(cell, ThingPlaceMode.Near, out Thing dropped))
            {
                dropped.SetForbidden(true, false);
            }
        }

        private bool TooLong()
        {
            return Find.TickManager.TicksGame > huntStartTick + MaxHuntTicks;
        }
    }

    // A = 바닥에 있는 음식. job.count개(0이면 전부)를 소지품에 넣습니다.
    public class JobDriver_PilgrimPickUp : JobDriver_Pilgrim
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return job.count > 0
                ? pawn.Reserve(TargetA, job, JobGiver_PilgrimEat.PantrySharers, Mathf.Min(job.count, TargetThingA.stackCount), null, errorOnFailed)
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

    // A = 집 안 바닥. 가진 재료를 모두 내려놓습니다.
    public class JobDriver_PilgrimStore : JobDriver_Pilgrim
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
            yield return Toils_General.Do(() =>
            {
                foreach (Thing food in pawn.inventory.innerContainer.Where(PilgrimUtility.IsRaw).ToList())
                {
                    Camp.PutInPantry(pawn, food);
                }
            });
        }
    }
    // A = 집 앞의 사냥감.
    public class JobDriver_PilgrimButcher : JobDriver_Pilgrim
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
                    if (!PilgrimUtility.IsRawMeat(product) || !pawn.inventory.innerContainer.TryAdd(product))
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

    // A = 모닥불, B = 집 안에 둔 재료의 칸(없으면 모닥불 칸). 재료가 넉넉하면 4개, 모자라면 1개씩 간단한 식사를 만들어 바닥에 둡니다.
    public class JobDriver_PilgrimCook : JobDriver_Pilgrim
    {
        public const float NutritionPerMeal = 0.5f;
        public const float CookedGain = 1.8f; // 재료 0.5가 영양 0.9인 식사가 됩니다(게임과 같은 비율).
        private const int BatchMeals = 4;
        private const int TicksPerMeal = 300;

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

        private int MealsFrom(float nutrition)
        {
            return nutrition >= BatchMeals * NutritionPerMeal - 0.001f ? BatchMeals : nutrition >= NutritionPerMeal - 0.001f ? 1 : 0;
        }

        // 만들 개수를 정하고, 자기가 가진 재료로 모자란 만큼만 집 안 재료에서 챙깁니다.
        private void TakeIngredients()
        {
            float own = PilgrimUtility.Nutrition(pawn, PilgrimUtility.IsRaw);
            int meals = MealsFrom(own + Camp.PantryNutrition(pawn, PilgrimUtility.IsRaw));
            if (meals == 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            job.count = meals;
            float needed = meals * NutritionPerMeal - own;
            foreach (Thing food in Camp.Pantry(pawn).Where(PilgrimUtility.IsRaw).ToList())
            {
                if (needed <= 0.001f)
                {
                    break;
                }

                float each = food.GetStatValue(StatDefOf.Nutrition);
                int used = Mathf.Min(food.stackCount, Mathf.CeilToInt(needed / each - 0.001f));
                needed -= used * each;
                pawn.inventory.innerContainer.TryAdd(food.SplitOff(used));
            }
        }

        private void Cook()
        {
            int meals = MealsFrom(PilgrimUtility.Nutrition(pawn, PilgrimUtility.IsRaw));
            if (meals == 0)
            {
                return;
            }

            float needed = meals * NutritionPerMeal;
            foreach (Thing food in pawn.inventory.innerContainer.Where(PilgrimUtility.IsRaw).ToList())
            {
                if (needed <= 0.001f)
                {
                    break;
                }

                float each = food.GetStatValue(StatDefOf.Nutrition);
                int used = Mathf.Min(food.stackCount, Mathf.CeilToInt(needed / each - 0.001f));
                needed -= used * each;
                food.SplitOff(used).Destroy();
            }

            Thing made = ThingMaker.MakeThing(ThingDefOf.MealSimple);
            made.stackCount = meals;
            if (pawn.inventory.innerContainer.TryAdd(made, false))
            {
                Camp.PutInPantry(pawn, made);
            }
        }
    }
    // A = 기도 자리, B = 영혼나무. 의식 참석(AnimaPilgrims_Attend)이면 의식이 끝날 때까지 자리를 지킵니다.
    public class JobDriver_PilgrimPray : JobDriver_Pilgrim
    {
        private const int PrayTicks = 2500;
        private bool praying;

        public bool Praying => praying;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref praying, "praying");
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            Toil pray = ToilMaker.MakeToil("AnimaPilgrims_Pray");
            pray.initAction = () => praying = true;
            pray.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(TargetB);
                if (pawn.IsHashIntervalTick(100))
                {
                    FleckMaker.ThrowMetaIcon(pawn.Position, pawn.Map, FleckDefOf.Meditating);
                }
            };
            pray.handlingFacing = true;
            pray.socialMode = RandomSocialMode.Off;
            if (job.def == PilgrimDefOf.AnimaPilgrims_Attend)
            {
                pray.defaultCompleteMode = ToilCompleteMode.Never;
                pray.AddEndCondition(() => Camp?.Phase == PilgrimPhase.Ritual ? JobCondition.Ongoing : JobCondition.Succeeded);
            }
            else
            {
                pray.defaultCompleteMode = ToilCompleteMode.Delay;
                pray.defaultDuration = PrayTicks;
            }

            yield return pray;
        }
    }

    // A = 영혼나무, B = 나무 앞 자리. 모두 모이면 대표 한 명이 2시간 동안 의식을 이끕니다.
    public class JobDriver_PilgrimRitual : JobDriver_Pilgrim
    {
        private const int RitualTicks = GenDate.TicksPerHour * 2;
        private bool performing;

        public bool Performing => performing;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref performing, "performing");
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Camp?.Phase != PilgrimPhase.Ritual);
            yield return TargetB.IsValid && TargetB.Cell != default
                ? Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell)
                : Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil wait = ToilMaker.MakeToil("AnimaPilgrims_WaitCrowd");
            wait.tickAction = () =>
            {
                FaceCrowd();
                if (Camp.CrowdReady)
                {
                    ReadyForNextToil();
                }
            };
            wait.handlingFacing = true;
            wait.defaultCompleteMode = ToilCompleteMode.Never;
            yield return wait;

            Toil ritual = ToilMaker.MakeToil("AnimaPilgrims_Ritual");
            ritual.initAction = () => performing = true;
            ritual.tickAction = FaceCrowd;
            ritual.handlingFacing = true;
            ritual.socialMode = RandomSocialMode.Off;
            ritual.defaultCompleteMode = ToilCompleteMode.Delay;
            ritual.defaultDuration = RitualTicks;
            ritual.WithProgressBarToilDelay(TargetIndex.A);
            ritual.PlaySustainerOrSound(() => PilgrimCeremony.SpeechSound(pawn));
            yield return ritual;
            yield return Toils_General.Do(() => Camp.CompleteRitual(pawn));
        }

        // 나무를 등지고 모인 사람들을 바라봅니다.
        private void FaceCrowd()
        {
            pawn.rotationTracker.FaceCell(pawn.Position + (pawn.Position - TargetA.Cell));
        }
    }
}
