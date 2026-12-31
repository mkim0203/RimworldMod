using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace SquadOrders
{
    // 게임이 정착민 이름표를 그릴 때 머리 위에 약효 아이콘도 그립니다.
    [HarmonyPatch(typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay))]
    public static class Patch_DrugIcons
    {
        private const float HeadOffsetZ = 0.8f;
        private const float SpentAlpha = 0.2f;
        private const float MinSize = 12f;

        private const float RefreshSeconds = 1f;

        private struct Icon
        {
            public ThingDef drug;
            public float remaining;
        }

        private class IconCache
        {
            public float nextRefresh;
            public readonly List<Icon> icons = new List<Icon>();
        }

        private static readonly ConditionalWeakTable<Pawn, IconCache> Caches = new ConditionalWeakTable<Pawn, IconCache>();

        public static void Postfix(Pawn ___pawn)
        {
            SquadOrdersSettings settings = SquadOrdersMod.Settings;
            if (!settings.drugIcons || Event.current.type != EventType.Repaint)
            {
                return;
            }

            Pawn pawn = ___pawn;
            if (!pawn.Spawned || !(pawn.IsColonist || pawn.IsSlaveOfColony)
                || (settings.drugIconsDraftedOnly && !pawn.Drafted)
                || pawn.Position.Fogged(pawn.Map))
            {
                return;
            }

            List<Icon> icons = IconsFor(pawn);
            if (icons.Count == 0)
            {
                return;
            }

            float size = Mathf.Max(Find.CameraDriver.CellSizePixels * settings.drugIconSize, MinSize);
            Vector2 head = GenMapUI.LabelDrawPosFor(pawn, HeadOffsetZ);
            float x = head.x - size * icons.Count / 2f;
            Color oldColor = GUI.color;
            foreach (Icon icon in icons)
            {
                DrawIcon(new Rect(x, head.y - size, size, size), icon.drug, icon.remaining);
                x += size;
            }

            GUI.color = oldColor;
        }

        // 그리기는 정착민을 따라 매 프레임 하고, 약효 계산은 정착민마다 실제 시간 1초에 한 번만 합니다.
        private static List<Icon> IconsFor(Pawn pawn)
        {
            IconCache cache = Caches.GetOrCreateValue(pawn);
            float now = Time.realtimeSinceStartup;
            if (now < cache.nextRefresh)
            {
                return cache.icons;
            }

            cache.nextRefresh = now + RefreshSeconds;
            cache.icons.Clear();
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (DrugEffects.TryGetDrug(hediffs[i].def, out ThingDef drug) && drug.uiIcon != null)
                {
                    cache.icons.Add(new Icon { drug = drug, remaining = DrugEffects.Remaining(pawn, hediffs[i]) });
                }
            }

            return cache.icons;
        }

        // 전체는 흐리게, 남은 만큼은 아래쪽부터 진하게 그려 위에서 아래로 사라지게 합니다.
        private static void DrawIcon(Rect rect, ThingDef drug, float remaining)
        {
            Color color = drug.uiIconColor;
            GUI.color = new Color(color.r, color.g, color.b, color.a * SpentAlpha);
            GUI.DrawTexture(rect, drug.uiIcon);

            GUI.color = color;
            Rect left = new Rect(rect.x, rect.yMax - rect.height * remaining, rect.width, rect.height * remaining);
            GUI.DrawTextureWithTexCoords(left, drug.uiIcon, new Rect(0f, 0f, 1f, remaining));
        }
    }
}