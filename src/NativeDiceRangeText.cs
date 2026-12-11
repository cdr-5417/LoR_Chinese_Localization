using TMPro;
using UnityEngine;

namespace LorTextOverrideTest
{
    // Bound only to the game's explicit dice-range field, never inferred from text content.
    public sealed class NativeDiceRangeText : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI text;
        [SerializeField] private TMP_FontAsset nativeFont;
        [SerializeField] private bool applied, nativeWrapping;

        internal static void Bind(TextMeshProUGUI target)
        {
            if (target == null) return;
            var binding = target.GetComponent<NativeDiceRangeText>();
            if (binding == null) binding = target.gameObject.AddComponent<NativeDiceRangeText>();
            binding.text = target;
            binding.Refresh();
        }

        internal TMP_FontAsset SelectFont(ChineseStaticFontRouteState route)
        {
            // Remember the original asset across populated Unity clones. Respect a new
            // font assigned by the game or another mod rather than forcing a named asset.
            TMP_FontAsset candidate = route != null ? route.SourceFont(text) : text.font;
            if (candidate != null && !LoRTextSupport.ChineseFontRoles.IsStable(candidate)) nativeFont = candidate;
            return nativeFont;
        }

        internal void Refresh()
        {
            if (text == null) return;
            if (ModSettings.IsChinese)
            {
                if (!applied || text.enableWordWrapping) nativeWrapping = text.enableWordWrapping;
                if (text.enableWordWrapping) text.enableWordWrapping = false;
                applied = true;
            }
            else Restore();
        }

        private void Restore()
        {
            if (!applied || text == null) return;
            if (!text.enableWordWrapping) text.enableWordWrapping = nativeWrapping;
            applied = false;
        }
        private void OnEnable() { Refresh(); }
        private void LateUpdate()
        {
            if (text != null && (applied != (ModSettings.IsChinese) ||
                (applied && text.enableWordWrapping))) Refresh();
        }
        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); }
    }
}