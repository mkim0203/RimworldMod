using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace FrontierRaids
{
    // 호환 패치: Visible Raid Points (visibleraidpoints.1trickPwnyta). 그 모드가 켜져 있을 때만 적용, 그 모드 파일은 수정하지 않음.
    // 이유 (2026-12-20 사용자 요청): 그 모드는 VisibleRaidPointsSettings.IncidentWorkerTypeEnabled(Type)에서 습격 워커 종류를
    //   정확히 같은 타입(type == typeof(IncidentWorker_RaidEnemy))으로만 비교해서, 그 하위 클래스인 이 모드의 습격은
    //   편지에 레이드 포인트가 붙지 않음(그 모드 1.6 소스로 확인).
    // → 이 모드의 습격 워커는 그 모드 설정의 "적대 습격(RaidEnemy)" 항목을 그대로 따르게 합니다.
    [HarmonyPatch]
    public static class Patch_VisibleRaidPoints_Compat
    {
        private const string SettingsTypeName = "VisibleRaidPoints.VisibleRaidPointsSettings";

        public static bool Prepare()
        {
            return TargetMethod() != null;
        }

        public static MethodBase TargetMethod()
        {
            Type settings = AccessTools.TypeByName(SettingsTypeName);
            return settings == null ? null : AccessTools.Method(settings, "IncidentWorkerTypeEnabled", new[] { typeof(Type) });
        }

        public static void Postfix(Type type, ref bool __result)
        {
            if (__result || type == null || !typeof(IncidentWorker_FrontierRaid).IsAssignableFrom(type))
            {
                return;
            }

            Type settings = AccessTools.TypeByName(SettingsTypeName);
            FieldInfo raidEnemy = settings == null ? null : AccessTools.Field(settings, "RaidEnemy");
            __result = raidEnemy == null || (bool)raidEnemy.GetValue(null);
        }
    }
}
