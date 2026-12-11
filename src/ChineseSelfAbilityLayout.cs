using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace LorTextOverrideTest
{
    // A fixed-height card sometimes has unused vertical room below its dice.
    // Spend only that room; never move a die outside the original card/list.
    public sealed class ChineseSelfAbilityLayout : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI text;
        [SerializeField] private RectTransform row, list;
        [SerializeField] private VerticalLayoutGroup layout;
        [SerializeField] private Vector2 nativeTextSize,nativeRowSize,writtenTextSize,writtenRowSize;
        [SerializeField] private bool captured,applied;
        private bool busy,dirty=true,lastChinese;
        private string lastText;
        private TMP_FontAsset lastFont;
        private float lastWidth,lastListHeight,lastMax,lastPreferred;
        private bool lastAuto;
        internal static void Bind(TextMeshProUGUI target)
        {
            if(target==null)return;
            var state=target.GetComponent<ChineseSelfAbilityLayout>();
            if(state==null)state=target.gameObject.AddComponent<ChineseSelfAbilityLayout>();
            state.text=target;state.Refresh();
        }
        private bool Chinese { get {return ModSettings.IsChinese;} }
        internal void Refresh()
        {
            if(busy || text==null)return;
            busy=true;
            try {
                if(!captured) {
                    row=text.transform.parent as RectTransform;
                    list=row==null?null:row.parent as RectTransform;
                    layout=list==null?null:list.GetComponent<VerticalLayoutGroup>();
                    if(layout==null)return;
                    nativeTextSize=text.rectTransform.sizeDelta;nativeRowSize=row.sizeDelta;captured=true;
                }
                Restore();
                // Fixed-size or externally driven layouts retain their own policy.
                if(Chinese && text.enableAutoSizing && row.gameObject.activeSelf &&
                    !layout.childControlHeight && !layout.childForceExpandHeight) {
                    nativeTextSize=text.rectTransform.sizeDelta;nativeRowSize=row.sizeDelta;
                    LayoutRebuilder.ForceRebuildLayoutImmediate(list);
                    float spare=Mathf.Max(0,list.rect.height-layout.preferredHeight);
                    // TMP expects usable width here and adds its vertical margins to the result.
                    float width=Mathf.Max(0,text.rectTransform.rect.width-text.margin.x-text.margin.z);
                    float required=Mathf.Max(0,text.GetPreferredValues(text.text,width,float.PositiveInfinity).y-text.rectTransform.rect.height);
                    // Tiny padding avoids a floating-point fit threshold, scaled to prefab units.
                    float extra=required+text.fontSizeMax*.1f;
                    if(required>.01f && extra<=spare && !string.IsNullOrEmpty(text.text)) {
                        // A vertically stretched text already inherits part of the row growth.
                        float stretch=text.rectTransform.anchorMax.y-text.rectTransform.anchorMin.y;
                        writtenTextSize=nativeTextSize+new Vector2(0,extra*(1-stretch));
                        writtenRowSize=nativeRowSize+new Vector2(0,extra);
                        text.rectTransform.sizeDelta=writtenTextSize;row.sizeDelta=writtenRowSize;applied=true;
                        LayoutRebuilder.ForceRebuildLayoutImmediate(list);
                    }
                }
                Remember();
            } finally {busy=false;}
        }
        private void Restore()
        {
            if(!applied)return;
            if(text!=null && text.rectTransform.sizeDelta==writtenTextSize)text.rectTransform.sizeDelta=nativeTextSize;
            if(row!=null && row.sizeDelta==writtenRowSize)row.sizeDelta=nativeRowSize;
            applied=false;
        }
        private void Remember()
        {
            dirty=false;lastChinese=Chinese;lastText=text.text;lastFont=text.font;lastWidth=text.rectTransform.rect.width;
            lastListHeight=list.rect.height;lastMax=text.fontSizeMax;lastAuto=text.enableAutoSizing;lastPreferred=layout.preferredHeight;
        }
        private void OnEnable(){dirty=true;}
        private void LateUpdate()
        {
            if(text==null || list==null || layout==null)return;
            if(dirty || lastChinese!=Chinese || lastText!=text.text || lastFont!=text.font || lastAuto!=text.enableAutoSizing ||
                lastMax!=text.fontSizeMax || lastWidth!=text.rectTransform.rect.width || lastListHeight!=list.rect.height ||
                !Mathf.Approximately(lastPreferred,layout.preferredHeight))Refresh();
        }
        private void OnDisable(){Restore();dirty=true;}
        private void OnDestroy(){Restore();}
    }
}