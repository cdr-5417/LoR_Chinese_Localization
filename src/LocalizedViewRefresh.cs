using System;
using HarmonyLib;
using UnityEngine;

namespace LorTextOverrideTest
{
    // These native views do not all use UITextDataLoader. Remember their actual
    // model argument instead of inferring localization IDs from displayed text.
    internal static class LocalizedViewRefresh
    {
        internal static void Install(Harmony harmony)
        {
            foreach (Type type in new[] { typeof(UI.UIFloorTitlePanel),
                typeof(UI.UIReviewStorySephirahSlot), typeof(UI.UICreatureRebattleSephirahSlot) })
            {
                var method = AccessTools.Method(type, "SetData", new[] { typeof(SephirahType) });
                if (method != null) harmony.Patch(method,
                    postfix: new HarmonyMethod(typeof(LocalizedViewRefresh), "Remember"));
            }
        }

        private static void Remember(Component __instance, SephirahType __0)
        {
            var binding = __instance.GetComponent<SephirahViewBinding>();
            if (binding == null) binding = __instance.gameObject.AddComponent<SephirahViewBinding>();
            binding.View = __instance;
            binding.Floor = __0;
        }

        internal static void Refresh()
        {
            foreach (SephirahViewBinding binding in Resources.FindObjectsOfTypeAll<SephirahViewBinding>())
            {
                if (!binding.gameObject.scene.IsValid() || !binding.gameObject.activeInHierarchy) continue;
                try { binding.Refresh(); }
                catch (Exception ex) { Debug.LogWarning("[LoRLayers] Floor view refresh: " + ex.Message); }
            }
            foreach (UI.UIBookStoryPanel view in Resources.FindObjectsOfTypeAll<UI.UIBookStoryPanel>())
                if (view.gameObject.scene.IsValid() && view.gameObject.activeInHierarchy)
                    try { view.SetData(); }
                    catch (Exception ex) { Debug.LogWarning("[LoRLayers] Book story refresh: " + ex.Message); }
        }
    }

    public sealed class SephirahViewBinding : MonoBehaviour
    {
        internal Component View;
        internal SephirahType Floor;
        internal void Refresh()
        {
            var title = View as UI.UIFloorTitlePanel;
            if (title != null) { title.SetData(Floor); return; }
            // Calling SetData on archive slots would close/reopen episodes.
            // Update only the exact heading owned by the recorded floor.
            if (View == null) return;
            var field = AccessTools.Field(View.GetType(), "txt_sepText");
            var text = field == null ? null : field.GetValue(View) as TMPro.TextMeshProUGUI;
            if (text != null)
                text.text = TextDataModel.GetText(SephirahLocalizeText.GetSephirahLocalizeTextByType(Floor));

        }
    }
}
