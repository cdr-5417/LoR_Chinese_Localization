using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    internal static class ModCompatibility
    {
        private static readonly Harmony Harmony = new Harmony("codex.lor_text_override_test.compatibility");
        private static bool installed;
        private static MethodInfo clearKeywordCache;
        private static FieldInfo onlineInstance, onlineFlag;
        private static bool lastOnline;
        private static readonly string[] PassiveLayoutTypes = {
            "littlezuowenyouhua.UIPassiveSuccessionSlot_Patch",
            "littlezuowenyouhua.UIPassiveSuccessionPreviewPassiveSlot_Patch",
            "littlezuowenyouhua.UIPassiveSuccessionCenterPassiveSlot_Patch",
            "littlezuowenyouhua.UILibrarianEquipInfoSlot_Patch"
        };

        internal static void Install()
        {
            // Start runs after synchronous ModInitializer calls have finished.
            var host = new GameObject("LoRTextOverride.CompatibilitySetup");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<ModCompatibilitySetup>();
            Harmony.Patch(AccessTools.Method(typeof(GameSceneManager), "ActivateUIController"),
                prefix: new HarmonyMethod(typeof(ModCompatibility), "InstallExternal") { priority = Priority.First });
        }

        internal static void InstallExternal()
        {
            if (installed) return;
            installed = true;
            TryInstall("layout coordination", CoordinateLayouts);
            TryInstall("linked card text", InstallLinkedText);
            TryInstall("continuous Chinese card columns", delegate { EnhancedCardTextColumns.Install(Harmony); });
            TryInstall("explicit passive cost", delegate { PassiveCostCompatibility.Install(Harmony); });
            TryInstall("dice number layout", delegate { EnhancedRangeLayoutCompatibility.Install(Harmony); });
            TryInstall("keyword cache", delegate {
                Type cache = LoRTextSupport.LoadedTypeLookup.Find("LS_DisplayUtil.DescInitCache");
                if (cache != null) clearKeywordCache = AccessTools.Method(cache, "ClearAllCache");
                ClearDescriptionCaches();
            });
            TryInstall("translated state names", delegate { KeywordTranslationCompatibility.Install(Harmony); });
            TryInstall("offline descriptions", InstallOnlineDescriptions);
            TryInstall("aggro UI lifetime", delegate { AggroUiCompatibility.Install(Harmony); });
        }

        private static void TryInstall(string feature, Action action)
        {
            try { action(); }
            catch (Exception ex) { Debug.LogError("[LoRCompatibility] Failed " + feature + ": " + ex); }
        }

        private static void CoordinateLayouts()
        {
            bool enhanced = EnhancedCardProviders.FindTypes("BattleCardEnhancedView.CardViewPatches").Length != 0;
            int removed = 0;
            foreach (MethodBase original in HarmonyLib.Harmony.GetAllPatchedMethods().ToArray())
            {
                Patches info = HarmonyLib.Harmony.GetPatchInfo(original);
                if (info == null) continue;
                var patches = info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers);
                foreach (Patch patch in patches.ToArray())
                {
                    Type type = patch.PatchMethod.DeclaringType;
                    if (type == null) continue;
                    bool passiveLayout = PassiveLayoutTypes.Contains(type.FullName);
                    bool cardLayout = type.Namespace == "littlezuowenyouhua" &&
                        (type.Name.StartsWith("BattleDiceCardUI_", StringComparison.Ordinal) ||
                         type.Name.StartsWith("UIDetailCardSlot_", StringComparison.Ordinal) ||
                         type.Name.StartsWith("UIDetailEgoCardSlot_", StringComparison.Ordinal));
                    bool duplicateScroll = enhanced && type.FullName == "ScrollableCardPageMod.ScrollableCardPage";
                    if (!passiveLayout && !cardLayout && !duplicateScroll) continue;
                    Harmony.Unpatch(original, patch.PatchMethod);
                    removed++;
                }
            }
            Debug.Log("[LoRCompatibility] Layout callbacks coordinated: " + removed +
                "; card scroll provider=" + (enhanced ? "BattleCardEnhancedView" : "native/ScrollableCardInfo"));
        }

        private static void InstallLinkedText()
        {
            Type[] views = EnhancedCardProviders.FindTypes("BattleCardEnhancedView.CardViewPatches");
            if (views.Length == 0) return;
            // BCEV chooses a version at runtime. Register each loaded provider;
            // only the method belonging to the active provider will be called.
            foreach (Type view in views)
            {
                MethodInfo configure = AccessTools.Method(view, "ConfigureBattleCard");
                if (configure != null)
                    Harmony.Patch(configure, postfix: new HarmonyMethod(typeof(ModCompatibility), "AfterBattleCard"));
            }
            // Inventory code creates its overflow objects in a prefix of SetData.
            Harmony.Patch(AccessTools.Method(typeof(UI.UIDetailCardSlot), "SetData"),
                postfix: new HarmonyMethod(typeof(ModCompatibility), "AfterDetailCard") { priority = Priority.Last });
            Harmony.Patch(AccessTools.Method(typeof(UI.UIDetailEgoCardSlot), "SetData"),
                postfix: new HarmonyMethod(typeof(ModCompatibility), "AfterDetailCard") { priority = Priority.Last });
            Harmony.Patch(AccessTools.Method(typeof(TextMeshProUGUI), "OnPreRenderCanvas"),
                prefix: new HarmonyMethod(typeof(ModCompatibility), "BeforeLinkedRender") { priority = Priority.Last });
            Debug.Log("[LoRCompatibility] Enhanced card overflow text registered.");
        }

        private static void AfterBattleCard(BattleDiceCardUI __0)
        {
            if (__0 == null) return;
            BindCardTexts(__0, ChineseDiceText.StandardSize, ChineseDiceText.SelfStandardSize);
        }

        private static void AfterDetailCard(Component __instance)
        {
            if (__instance == null) return;
            BindCardTexts(__instance, ChineseDiceText.DetailSize, ChineseDiceText.SelfDetailSize);
        }

        private static void BindCardTexts(Component card, float abilitySize, float selfSize)
        {
            FieldInfo selfField = AccessTools.Field(card.GetType(), "txt_selfAbility");
            var self = selfField == null ? null : selfField.GetValue(card) as TextMeshProUGUI;
            if (self != null) ChineseDiceText.Bind(self, selfSize);
            foreach (var text in card.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                var linked = text.linkedTextComponent as TextMeshProUGUI;
                if (linked == null || linked.name != "[Text]Behaviour_Ability_Overflow") continue;
                var battleRow = text.GetComponentInParent<BattleDiceCard_BehaviourDescUI>();
                var detailRow = text.GetComponentInParent<UI.UIDetailCardDescSlot>();
                if (battleRow == null && detailRow == null) continue;
                ChineseDiceText.Bind(text, abilitySize);
                var binding = linked.GetComponent<ChineseLinkedAbilityText>();
                if (binding == null) binding = linked.gameObject.AddComponent<ChineseLinkedAbilityText>();
                binding.Bind(text, linked);
            }
        }

        private static void BeforeLinkedRender(TextMeshProUGUI __instance)
        {
            var binding = __instance.GetComponent<ChineseLinkedAbilityText>();
            if (binding != null && binding.isActiveAndEnabled) binding.Refresh();
        }

        internal static void ClearDescriptionCaches()
        {
            KeywordTranslationCompatibility.Clear();
            if (clearKeywordCache != null) clearKeywordCache.Invoke(null, null);
        }

        private static void InstallOnlineDescriptions()
        {
            Type mod = LoRTextSupport.LoadedTypeLookup.Find("MultiplayerRuinaOnline.Mod");
            Type descriptions = LoRTextSupport.LoadedTypeLookup.Find("MultiplayerRuinaOnline.Prefixes.PassiveDescXmlList");
            if (mod == null || descriptions == null) return;
            onlineInstance = AccessTools.Field(mod, "instance");
            onlineFlag = AccessTools.Field(mod, "online");
            if (onlineInstance == null || onlineFlag == null) return;
            Harmony.Patch(AccessTools.Method(descriptions, "GetDesc"),
                prefix: new HarmonyMethod(typeof(ModCompatibility), "BeforeOnlineDescription"));
            Type cards = LoRTextSupport.LoadedTypeLookup.Find("MultiplayerRuinaOnline.Prefixes.BattleCardDescXmlList");
            if (cards != null)
                foreach (string method in new[] { "GetAbilityDesc", "GetBehaviourDesc" })
                    Harmony.Patch(AccessTools.Method(cards, method),
                        prefix: new HarmonyMethod(typeof(ModCompatibility), "BeforeOnlineDescription"));
            Type dice = LoRTextSupport.LoadedTypeLookup.Find("MultiplayerRuinaOnline.Prefixes.BattleCardAbilityDescXmlList");
            if (dice != null)
                Harmony.Patch(AccessTools.Method(dice, "GetAbilityDesc"),
                    prefix: new HarmonyMethod(typeof(ModCompatibility), "BeforeOnlineOnly"));
            Type abnormalities = LoRTextSupport.LoadedTypeLookup.Find("MultiplayerRuinaOnline.Prefixes.AbnormalityCardDescXmlList");
            if (abnormalities != null)
                Harmony.Patch(AccessTools.Method(abnormalities, "GetAbnormalityCard"),
                    prefix: new HarmonyMethod(typeof(ModCompatibility), "BeforeOnlineOnly"));
            Debug.Log("[LoRCompatibility] Multiplayer descriptions scoped to online mode.");
        }

        private static bool IsOnline()
        {
            object instance = onlineInstance.GetValue(null);
            bool online = instance != null && (bool)onlineFlag.GetValue(instance);
            if (online != lastOnline)
            {
                lastOnline = online;
                ClearDescriptionCaches();
            }
            return online;
        }

        private static bool BeforeOnlineOnly(ref bool __result)
        {
            if (IsOnline()) return true;
            __result = true;
            return false;
        }

        private static bool BeforeOnlineDescription(LorId __1, ref bool __result)
        {
            if (IsOnline() && __1 != null && string.IsNullOrEmpty(__1.packageId)) return true;
            // This method is itself a Harmony prefix. Its true result allows
            // the game's localized getter and the other postfixes to run.
            __result = true;
            return false;
        }
    }

    // The numeric-style mod writes coordinates for the native prefab. BCEV has
    // already changed its anchors, so those coordinates move digits outside its mask.
    // Keep its text/color changes and preserve the active layout provider's geometry.
    internal static class EnhancedRangeLayoutCompatibility
    {
        private static Type[] controllerTypes = new Type[0];
        private static readonly FieldInfo BattleRange = AccessTools.Field(typeof(BattleDiceCard_BehaviourDescUI), "txt_range");
        private static readonly FieldInfo DetailRange = AccessTools.Field(typeof(UI.UIDetailCardDescSlot), "txt_range");

        internal struct SavedLayout
        {
            internal TextMeshProUGUI Text;
            internal Vector2 Size;
            internal Vector3 Position;
            internal float Spacing;
        }

        internal static void Install(Harmony harmony)
        {
            controllerTypes = EnhancedCardProviders.FindTypes("BattleCardEnhancedView.AbilityDescSizeController");
            Type styling = LoRTextSupport.LoadedTypeLookup.Find("RuinaFix.RuinaFixPatches");
            if (controllerTypes.Length == 0 || styling == null) return;
            foreach (string method in new[] { "UIDetailCardDescSlot_SetText_Pre", "BattleDiceCard_BehaviourDescUI_SetText_Pre" })
            {
                MethodInfo target = AccessTools.Method(styling, method);
                if (target == null) continue;
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(EnhancedRangeLayoutCompatibility), "BeforeStyle"),
                    postfix: new HarmonyMethod(typeof(EnhancedRangeLayoutCompatibility), "AfterStyle"));
            }
            Debug.Log("[LoRCompatibility] Numeric styling preserves enhanced card coordinates.");
        }

        private static void BeforeStyle(Component __0, out SavedLayout __state)
        {
            __state = new SavedLayout();
            if (__0 == null) return;
            bool enhanced = false;
            foreach (Type type in controllerTypes)
                if (__0.GetComponent(type) != null) { enhanced = true; break; }
            if (!enhanced) return;
            var range = (__0 is UI.UIDetailCardDescSlot ? DetailRange : BattleRange).GetValue(__0) as TextMeshProUGUI;
            if (range == null) return;
            __state.Text = range;
            __state.Size = range.rectTransform.sizeDelta;
            __state.Position = range.rectTransform.localPosition;
            __state.Spacing = range.characterSpacing;
        }

        private static void AfterStyle(SavedLayout __state)
        {
            var range = __state.Text;
            if (range == null) return;
            range.rectTransform.sizeDelta = __state.Size;
            range.rectTransform.localPosition = __state.Position;
            range.characterSpacing = __state.Spacing;
        }
    }

    public sealed class ModCompatibilitySetup : MonoBehaviour
    {
        private void Start()
        {
            ModCompatibility.InstallExternal();
            Destroy(gameObject);
        }
    }

    public sealed class ChineseLinkedAbilityText : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI source, target;
        [SerializeField] private float originalSize, writtenSize;
        [SerializeField] private bool originalAuto, applied, captured;

        internal void Bind(TextMeshProUGUI owner, TextMeshProUGUI overflow)
        {
            source = owner;
            target = overflow;
            if (!captured)
            {
                originalSize = target.fontSize;
                originalAuto = target.enableAutoSizing;
                captured = true;
            }
            Refresh();
        }

        internal void Refresh()
        {
            if (target == null || !isActiveAndEnabled) return;
            if (ModSettings.IsChinese && source != null && source.linkedTextComponent == target)
            {
                writtenSize = source.fontSize;
                target.enableAutoSizing = false;
                if (!Mathf.Approximately(target.fontSize, writtenSize)) target.fontSize = writtenSize;
                applied = true;
            }
            else Restore();
        }

        private void Restore()
        {
            if (!applied || target == null) return;
            if (Mathf.Approximately(target.fontSize, writtenSize)) target.fontSize = originalSize;
            if (!target.enableAutoSizing) target.enableAutoSizing = originalAuto;
            applied = false;
        }

        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); }
    }
}
