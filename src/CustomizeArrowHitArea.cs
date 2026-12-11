using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    internal static class CustomizeArrowHitArea
    {
        private const float MinimumSize = 40f;

        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(UI.UICustomizeHairPanel), "Show"),
                postfix: new HarmonyMethod(typeof(CustomizeArrowHitArea), "AfterHair"));
            harmony.Patch(AccessTools.Method(typeof(UI.UICustomizeFacePanel), "Show"),
                postfix: new HarmonyMethod(typeof(CustomizeArrowHitArea), "AfterFace"));
        }

        private static void AfterHair(Button ___frontHairLeftArrow, Button ___frontHairRightArrow,
            Button ___backHairLeftArrow, Button ___backHairRightArrow,
            List<UI.UICustomizeSingleSlot> ___frontHairSlotList,
            List<UI.UICustomizeSingleSlot> ___backHairSlotList)
        {
            ApplyPair(___frontHairLeftArrow, ___frontHairRightArrow,
                ___frontHairSlotList != null && ___frontHairSlotList.Count > 0 ? ___frontHairSlotList[0] : null);
            ApplyPair(___backHairLeftArrow, ___backHairRightArrow,
                ___backHairSlotList != null && ___backHairSlotList.Count > 0 ? ___backHairSlotList[0] : null);
        }

        private static void AfterFace(Button ___leftArrow, Button ___rightArrow,
            List<UI.UICustomizeTripleSlot> ___FaceSlotList)
        {
            ApplyPair(___leftArrow, ___rightArrow,
                ___FaceSlotList != null && ___FaceSlotList.Count > 0 ? ___FaceSlotList[0] : null);
        }

        private static void ApplyPair(Button left, Button right, Component firstSlot)
        {
            if (firstSlot == null) return;
            Transform list = firstSlot.transform.parent;
            Apply(left, list);
            Apply(right, list);
        }

        internal static void Apply(Button button, Transform list)
        {
            if (button == null || list == null) return;
            RectTransform rect = button.transform as RectTransform;
            if (rect == null || rect.parent == null || rect.parent != list.parent) return;
            LayoutGroup layout = rect.parent.GetComponent<LayoutGroup>();
            if (layout != null && layout.isActiveAndEnabled) return;

            // The native transparent item targets are later siblings and steal
            // arrow clicks. Move only past this list, keeping later overlays on top.
            if (rect.GetSiblingIndex() < list.GetSiblingIndex())
                rect.SetSiblingIndex(list.GetSiblingIndex());

            Image target = button.GetComponent<Image>();
            if (target == null || !target.raycastTarget || target.color.a != 0f) return;
            Vector2 center = new Vector2(.5f, .5f);
            if (rect.anchorMin != center || rect.anchorMax != center || rect.pivot != center) return;
            // Native artwork and gamepad controls are centered fixed-size children.
            // If another mod changes that layout, still fix order without resizing it.
            for (int i = 0; i < rect.childCount; i++)
            {
                RectTransform child = rect.GetChild(i) as RectTransform;
                if (child != null && (child.anchorMin != center || child.anchorMax != center)) return;
            }
            Vector2 size = rect.sizeDelta;
            Vector2 wanted = new Vector2(Mathf.Max(size.x, MinimumSize), Mathf.Max(size.y, MinimumSize));
            if (size != wanted) rect.sizeDelta = wanted;
            // Do not replace callbacks, navigation or the native first/last-page
            // interactable flags. No per-frame work or retained scene references.
        }
    }
}
