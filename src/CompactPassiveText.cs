using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LorTextOverrideTest
{
    // Keep the native side-by-side design. Only Chinese description styling and
    // the native height calculations change; names, costs, icons and input remain native.
    internal static class CompactPassiveText
    {
        internal sealed class Spec
        {
            internal Type Type;
            internal FieldInfo Name, Description, Frame, Panel, Model;
            internal MethodInfo Resize;
            internal float Minimum, Extra;
            internal Spec(Type type, string name, string desc, string frame, string panel, string model, float min, float extra)
            {
                Type=type; Name=AccessTools.Field(type,name); Description=AccessTools.Field(type,desc);
                Frame=AccessTools.Field(type,frame); Panel=AccessTools.Field(type,panel);
                if(model!=null) Model=AccessTools.Field(type,model);
                Resize=AccessTools.Method(type,type==typeof(UI.UILibrarianEquipInfoSlot)?"SetHeightSlotByText":"SetSize");
                Minimum=min; Extra=extra;
            }
        }
        internal static readonly Spec[] Specs = {
            new Spec(typeof(UI.UILibrarianEquipInfoSlot),"euipName","euipDesc","Frame","listRoot",null,30,5),
            new Spec(typeof(UI.UIPassiveSuccessionSlot),"txt_euipName","txt_euipDesc","Frame","panel","passivemodel",28,11),
            new Spec(typeof(UI.UIPassiveSuccessionCenterPassiveSlot),"txt_Name","txt_Desc","img_Frame","panel","passivemodel",30,12),
            new Spec(typeof(UI.UIPassiveSuccessionPreviewPassiveSlot),"txt_Name","txt_Desc","img_Frame","panel","passivemodel",30,12)
        };
        internal static readonly HashSet<CompactPassiveBinding> Active = new HashSet<CompactPassiveBinding>();
        internal static void Install(Harmony harmony)
        {
            foreach(var spec in Specs)
            {
                var methods=spec.Type==typeof(UI.UILibrarianEquipInfoSlot)?new[]{"SetData"}:
                    spec.Type==typeof(UI.UIPassiveSuccessionSlot)?new[]{"SetDataModel"}:
                    spec.Type==typeof(UI.UIPassiveSuccessionCenterPassiveSlot)?new[]{"SetData","SetDataOriginBook"}:new[]{"SetData"};
                foreach(string method in methods) harmony.Patch(AccessTools.Method(spec.Type,method),
                    prefix:new HarmonyMethod(typeof(CompactPassiveText),"BeforeData"),
                    postfix:new HarmonyMethod(typeof(CompactPassiveText),"AfterData"));
                foreach(string method in new[]{"SetEmptyDefault","SetDisable"})
                {
                    var target=AccessTools.Method(spec.Type,method);
                    if(target!=null) harmony.Patch(target,postfix:new HarmonyMethod(typeof(CompactPassiveText),"Empty"));
                }
            }
        }
        private static void BeforeData(Component __instance)
        {
            var binding=__instance.GetComponent<CompactPassiveBinding>();
            if(binding==null)
            {
                Spec spec=null;foreach(var candidate in Specs)if(candidate.Type==__instance.GetType()){spec=candidate;break;}
                if(spec==null || spec.Description.GetValue(__instance)==null)return;
                binding=__instance.gameObject.AddComponent<CompactPassiveBinding>();binding.Bind(__instance,spec);
            }
            binding.Style();
        }
        private static void AfterData(Component __instance)
        {
            var binding=__instance.GetComponent<CompactPassiveBinding>();
            if(binding==null)return;
            binding.HasData=binding.Passive()!=null;
            if(__instance is UI.UIPassiveSuccessionSlot && (bool)AccessTools.Field(__instance.GetType(),"isEmpty").GetValue(__instance))binding.HasData=false;
            binding.Reflow();
        }
        private static void Empty(Component __instance)
        {var binding=__instance.GetComponent<CompactPassiveBinding>();if(binding!=null)binding.HasData=false;}
        internal static void RefreshVisible()
        {
            foreach(var binding in Active)
            {
                if(binding==null || !binding.HasData)continue;
                try
                {
                    var passive=binding.Passive();if(passive==null)continue;
                    var info=new BookPassiveInfo{passive=passive};binding.Name.text=info.name;binding.Description.text=info.desc;binding.Reflow();
                }
                catch(Exception ex){Debug.LogWarning("[LoRLayers] Passive view refresh: "+ex.Message);}
            }
        }
    }
    public sealed class CompactPassiveBinding : MonoBehaviour
    {
        internal Component View;
        internal CompactPassiveText.Spec Spec;
        internal TextMeshProUGUI Name,Description;
        internal bool HasData;
        private RectTransform frame;
        private float originalSize, appliedSize;
        private bool originalAuto,originalWrap,applied;
        private TextAlignmentOptions originalAlignment;
        private string lastText,lastName,lastLanguage;
        private float lastWidth,lastNameWidth,lastFontSize;
        private TMP_FontAsset lastFont;
        private bool dirty=true;
        private CompactPassiveListRefresh parentRefresh;
        private readonly Vector3[] corners=new Vector3[4];
        internal void Bind(Component view,CompactPassiveText.Spec spec)
        {
            View=view;Spec=spec;Name=spec.Name.GetValue(view) as TextMeshProUGUI;
            Description=spec.Description.GetValue(view) as TextMeshProUGUI;
            var image=spec.Frame.GetValue(view) as Image;frame=image==null?null:image.rectTransform;
            originalSize=Description.fontSize;originalAuto=Description.enableAutoSizing;
            originalWrap=Description.enableWordWrapping;originalAlignment=Description.alignment;
            var panel=spec.Panel.GetValue(view) as Component;
            if(panel!=null)
            {
                parentRefresh=panel.GetComponent<CompactPassiveListRefresh>();
                if(parentRefresh==null)parentRefresh=panel.gameObject.AddComponent<CompactPassiveListRefresh>();
                parentRefresh.View=panel;
            }
        }
        internal PassiveXmlInfo Passive()
        {
            var normal=View as UI.UILibrarianEquipInfoSlot;
            if(normal!=null)return normal.Currentpassive==null?null:normal.Currentpassive.passive;
            var equipped=View as UI.UIPassiveSuccessionSlot;
            if(equipped!=null)return equipped.CurrentPassiveInfo==null?null:equipped.CurrentPassiveInfo.passive;
            var model=Spec.Model.GetValue(View) as PassiveModel;
            return model==null?null:model.originpassive;
        }
        internal void Style()
        {
            if(Description==null)return;
            if(ModSettings.IsChinese)
            {
                // A language setter / another mod may supply a fresh native size.
                if(!applied || Mathf.Abs(Description.fontSize-appliedSize)>.01f)originalSize=Description.fontSize;
                appliedSize=originalSize*.9f;
                Description.enableAutoSizing=false;Description.fontSize=appliedSize;
                Description.enableWordWrapping=true;Description.alignment=TextAlignmentOptions.TopLeft;applied=true;
            }
            else if(applied)
            {
                if(Mathf.Abs(Description.fontSize-appliedSize)<.01f)Description.fontSize=originalSize;
                Description.enableAutoSizing=originalAuto;Description.enableWordWrapping=originalWrap;
                Description.alignment=originalAlignment;applied=false;
            }
        }
        // Texts stay in their native columns. Account for actual offsets inside
        // the frame instead of adding a header row or a fixed extra line.
        private float RequiredHeight(TMP_Text text)
        {
            if(frame==null || text==null || !text.enabled || !text.gameObject.activeSelf)return 0;
            text.rectTransform.GetWorldCorners(corners);
            float top=frame.InverseTransformPoint(corners[1]).y;
            float scale=Mathf.Abs(frame.InverseTransformVector(text.transform.TransformVector(Vector3.up)).y);
            return frame.rect.yMax-top+text.preferredHeight*scale+3f;
        }
        internal void Reflow()
        {
            if(View==null)return;
            Style();
            PassiveViewportMargins.Apply(Description, ModSettings.IsChinese);
            if(HasData && Description.enabled)
            {
                if(Spec.Type==typeof(UI.UILibrarianEquipInfoSlot))
                {
                    Spec.Resize.Invoke(View,new object[]{false});
                    if(ModSettings.IsChinese)
                    {
                        var slot=(UI.UILibrarianEquipInfoSlot)View;
                        float height=Mathf.Ceil(Mathf.Max(slot.rect.rect.height,Mathf.Max(RequiredHeight(Description),RequiredHeight(Name))));
                        foreach(var rect in slot.rects)if(rect!=null)rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
                    }
                }
                else
                {
                    float preferred=Description.preferredHeight;
                    float height=preferred<=Spec.Minimum?Spec.Minimum:preferred+Spec.Extra;
                    if(ModSettings.IsChinese)height=Mathf.Ceil(Mathf.Max(height,Mathf.Max(RequiredHeight(Description),RequiredHeight(Name))));
                    Spec.Resize.Invoke(View,new object[]{height});
                }
                if(parentRefresh!=null)parentRefresh.Dirty=true;
            }
            lastText=Description.text;lastName=Name==null?null:Name.text;lastLanguage=TextDataModel.CurrentLanguage;
            lastWidth=Description.rectTransform.rect.width;lastNameWidth=Name==null?0:Name.rectTransform.rect.width;
            lastFont=Description.font;lastFontSize=Description.fontSize;dirty=false;
        }
        private void OnEnable(){CompactPassiveText.Active.Add(this);dirty=true;}
        private void OnDisable(){CompactPassiveText.Active.Remove(this);PassiveViewportMargins.Release(Description);}
        private void OnDestroy(){CompactPassiveText.Active.Remove(this);PassiveViewportMargins.Release(Description);}
        private void OnRectTransformDimensionsChange(){dirty=true;}
        private void LateUpdate()
        {
            if(Description==null || View==null)return;
            if(PassiveViewportMargins.Apply(Description, ModSettings.IsChinese))dirty=true;
            if(dirty || lastText!=Description.text || lastName!=(Name==null?null:Name.text) || lastLanguage!=TextDataModel.CurrentLanguage ||
                Mathf.Abs(lastWidth-Description.rectTransform.rect.width)>.1f || (Name!=null && Mathf.Abs(lastNameWidth-Name.rectTransform.rect.width)>.1f) ||
                lastFont!=Description.font || Mathf.Abs(lastFontSize-Description.fontSize)>.01f)Reflow();
        }
    }
    public sealed class CompactPassiveListRefresh : MonoBehaviour
    {
        internal Component View;
        internal bool Dirty;
        private static object Field(object view,string name){return AccessTools.Field(view.GetType(),name).GetValue(view);}
        private static void Call(object view,string name){AccessTools.Method(view.GetType(),name).Invoke(view,null);}
        private void LateUpdate()
        {
            if(!Dirty || View==null)return;Dirty=false;
            if(View is UI.UISetInfoSlotListSc)Call(View,"SetScrollSize");
            else if(View is UI.UIPassiveSuccessionList)
            {
                float height=50;
                foreach(UI.UIPassiveSuccessionSlot slot in (IEnumerable)Field(View,"slotlist"))
                    if(slot!=null && slot.gameObject.activeSelf && !(bool)Field(slot,"isEmpty"))height+=slot.rect.sizeDelta.y;
                height=Mathf.Max(height,(float)Field(View,"minimumheight"));
                var layout=Field(View,"rect_slotsLayout") as RectTransform;
                if(layout!=null)layout.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            }
            else if(View is UI.UIPassiveSuccessionCenterEquipBookSlot)
            {
                Call(View,"SetSize");
                var center=View.GetComponentInParent<UI.UIPassiveSuccessionCenterPanel>();
                if(center!=null)Call(center,"SetScrollSize");
            }
            else if(View is UI.UIPassiveSuccessionPreviewBookPanel)Call(View,"SetSize");
            var rect=View.transform as RectTransform;if(rect!=null)LayoutRebuilder.MarkLayoutForRebuild(rect);
        }
    }
}
