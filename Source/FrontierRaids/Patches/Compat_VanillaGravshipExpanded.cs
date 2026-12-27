using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace FrontierRaids
{
    // 호환 패치: Vanilla Gravship Expanded (vanillaexpanded.gravship). 그 모드가 켜져 있을 때만 적용, 그 모드 파일은 수정하지 않음.
    // 이유 (2026-12-28 오류 수정): 그 모드는 Building_GravEngine 하위 클래스를 쓰는 모든 ThingDef를 GravshipHelper.GravEngineDefs에 모아
    //   플레이어 엔진을 찾을 때 def.minifiedDef로도 검색함. 이 모드의 해적 엔진(FrontierRaids_PirateGravEngine)은 설치 해제가 안 돼
    //   minifiedDef가 null이라 ListerThings.ThingsOfDef(null)에서 "Invalid ThingRequest" 예외가 매 틱 남(플레이어 엔진이 없는 맵).
    // → 그 목록을 읽는 메서드들이 해적 엔진을 뺀 목록을 읽게 합니다. 목록 필드는 readonly라 직접 바꿀 수 없음.
    [HarmonyPatch]
    public static class Compat_VanillaGravshipExpanded
    {
        private const string HelperTypeName = "VanillaGravshipExpanded.GravshipHelper";

        // GravEngineDefs를 읽는 곳 (VGE 1.7 dll에서 확인)
        private static readonly string[][] Readers =
        {
            new[] { "VanillaGravshipExpanded.GravEngineTracker", "GetGravEngine_ListerThings" },
            new[] { "VanillaGravshipExpanded.GravshipHelper", "PlayerHasGravEngineUnderConstruction" },
            new[] { "VanillaGravshipExpanded.ListAllGravEngines_Patch", "ReturnAllGravEngines" },
            new[] { "VanillaGravshipExpanded.Map_AnyBuildingBlockingMapRemoval_Patch", "Postfix" },
            new[] { "VanillaGravshipExpanded.QuestPart_SubquestGenerator_Gravcores_CanGenerateSubquest_Patch", "ColonistsHaveAnyGravship" },
            new[] { "VanillaGravshipExpanded.PlaceWorker_OnlySingleGravEngine", "AllowsPlacing" },
            new[] { "VanillaGravshipExpanded.PlaceWorker_OnlySingleGravEngine", "DrawGhost" },
        };

        private static ThingDef[] filtered;

        public static bool Prepare()
        {
            return EnginesField() != null;
        }

        public static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string[] reader in Readers)
            {
                Type type = AccessTools.TypeByName(reader[0]);
                if (type == null)
                {
                    continue;
                }

                foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type).Where(m => m.Name == reader[1]))
                {
                    yield return method;
                }
            }
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo field = EnginesField();
            MethodInfo replacement = AccessTools.Method(typeof(Compat_VanillaGravshipExpanded), nameof(PlayerEngineDefs));
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.LoadsField(field))
                {
                    instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                    instruction.operand = replacement;
                }

                yield return instruction;
            }
        }

        public static ThingDef[] PlayerEngineDefs()
        {
            if (filtered == null)
            {
                ThingDef[] all = (ThingDef[])EnginesField().GetValue(null);
                filtered = all.Where(d => d.thingClass != typeof(Building_PirateGravEngine)).ToArray();
            }

            return filtered;
        }

        private static FieldInfo EnginesField()
        {
            Type helper = AccessTools.TypeByName(HelperTypeName);
            return helper == null ? null : AccessTools.Field(helper, "GravEngineDefs");
        }
    }

    // 호환 패치 (2026-12-28 오류 수정): VGE는 부양선 이륙·착륙에 플레이어 부양선용 처리를 붙이는데, 해적 부양선(습격 21)에도 실행됨.
    //   - LandingEnded Prefix·Postfix: 착륙 결과, 중력 데이터, 유지 보수 손실, 발사 보너스. 해적 엔진에는 VGE 확장 발사 정보가 없어
    //     TryTriggerLaunchBoon에서 NullReferenceException.
    //   - TakeoffEnded Prefix: 떠난 맵을 남길지 묻는 창/맵 버리기. 해적 부양선은 정착지 맵에서 떠나므로 절대 실행되면 안 됨.
    //   - InitiateTakeoff Postfix: 모든 정착민의 승무원 기쁨 기분 삭제.
    // → 해적 부양선이면 VGE의 이 메서드들을 건너뜁니다.
    [HarmonyPatch]
    public static class Compat_VanillaGravshipExpanded_PirateShip
    {
        private static readonly string[][] Targets =
        {
            new[] { "VanillaGravshipExpanded.WorldComponent_GravshipController_LandingEnded_Patch", "Prefix" },
            new[] { "VanillaGravshipExpanded.WorldComponent_GravshipController_LandingEnded_Patch", "Postfix" },
            new[] { "VanillaGravshipExpanded.WorldComponent_GravshipController_TakeoffEnded_Patch", "Prefix" },
            new[] { "VanillaGravshipExpanded.WorldComponent_GravshipController_InitiateTakeoff_Patch", "Postfix" },
        };

        private static readonly AccessTools.FieldRef<WorldComponent_GravshipController, Gravship> ControllerGravship =
            AccessTools.FieldRefAccess<WorldComponent_GravshipController, Gravship>("gravship");

        public static bool Prepare()
        {
            return TargetMethods().Any();
        }

        public static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string[] target in Targets)
            {
                Type type = AccessTools.TypeByName(target[0]);
                MethodInfo method = type == null ? null : AccessTools.Method(type, target[1]);
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        // 대상 메서드의 인자 이름(__instance, __state)이 Harmony 특수 이름과 겹쳐 __args로 읽습니다.
        public static bool Prefix(object[] __args)
        {
            object first = __args.Length > 0 ? __args[0] : null;
            if (first is WorldComponent_GravshipController controller)
            {
                return !PirateShipCutscene.IsPirate(ControllerGravship(controller));
            }

            // LandingEnded Postfix(state): 상태의 첫 값이 부양선. VGE Prefix를 건너뛰었으면 비어 있음.
            Gravship gravship = first == null ? null : AccessTools.Field(first.GetType(), "Item1")?.GetValue(first) as Gravship;
            return gravship != null && !PirateShipCutscene.IsPirate(gravship);
        }
    }
}