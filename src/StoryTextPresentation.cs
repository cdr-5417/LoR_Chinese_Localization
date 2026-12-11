using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
namespace LorTextOverrideTest
{
    internal static class StoryTextPresentation
    {
        private static readonly ConditionalWeakTable<Text, StoryTextBinding> Bindings = new ConditionalWeakTable<Text, StoryTextBinding>();
        internal static void Install(Harmony harmony)
        {
            harmony.Patch(AccessTools.PropertySetter(typeof(Text),"text"), prefix:new HarmonyMethod(typeof(StoryTextPresentation),"BeforeWrite"));
            harmony.Patch(AccessTools.Method(typeof(StoryScene.StoryManager),"ChangeFontByLanguage"),
                prefix:new HarmonyMethod(typeof(StoryTextPresentation),"BeforeLanguage"), postfix:new HarmonyMethod(typeof(StoryTextPresentation),"AfterLanguage"));
        }
        internal static StoryTextBinding Bind(Text text)
        {
            if(text==null) return null;
            StoryTextBinding binding;
            if(!Bindings.TryGetValue(text,out binding) || binding==null) {
                binding=text.GetComponent<StoryTextBinding>();
                if(binding==null) binding=text.gameObject.AddComponent<StoryTextBinding>();
                binding.Text=text; Bindings.Remove(text); Bindings.Add(text,binding);
            }
            return binding;
        }
        // Called by F6 through reflection: no cross-module compile/runtime dependency.
        public static void SetDisplayText(Text text,string value) { var b=Bind(text);if(b!=null)b.SetComplete(value); }
        public static WorkParser.Dialog VisibleDialog(StoryScene.StoryManager manager)
        {
            StoryTextBinding b;
            return manager!=null && manager.txtCurDialog!=null && Bindings.TryGetValue(manager.txtCurDialog,out b) && manager.txtCurDialog.color.a>0.01f ? b.Visible : null;
        }
        private static void BeforeWrite(Text __instance,ref string __0)
        {
            StoryTextBinding b;
            if(Bindings.TryGetValue(__instance,out b) && b!=null && b.enabled) __0=b.MapWrite(__0);
        }
        private static void BeforeLanguage(StoryScene.StoryManager __instance)
        {
            var b=__instance.txtCurDialog==null?null:__instance.txtCurDialog.GetComponent<StoryTextBinding>();
            if(b!=null)b.RestoreStyle();
        }
        private static void AfterLanguage(StoryScene.StoryManager __instance)
        {
            var b=__instance.txtCurDialog==null?null:__instance.txtCurDialog.GetComponent<StoryTextBinding>();
            if(b!=null)b.ApplyStyle();
        }
    }
    public sealed class StoryTextBinding : MonoBehaviour
    {
        internal Text Text;
        internal WorkParser.Dialog Visible;
        private WorkParser.Dialog pending, lastDialog;
        private string full, pendingFull;
        private int shown;
        private bool bypass, main, styled;
        private bool bestFit;
        private int fontSize, writtenSize;
        private float spacing;
        private HorizontalWrapMode horizontal;
        private VerticalWrapMode vertical;
        private LatinWordWrap plan;
        internal void Begin(WorkParser.Dialog dialog)
        {
            main=true;
            bool mono=dialog!=null && dialog.Teller=="Monologue";
            // Clear the outgoing ordinary line BEFORE the native coroutine moves
            // the text rectangle. Continuous monologues retain their native fade.
            if(mono && (lastDialog==null || lastDialog.Teller!="Monologue")) {
                WriteRaw(string.Empty); Visible=null; full=null;
            }
            pending=dialog; pendingFull=dialog==null?string.Empty:dialog.Content??string.Empty;
            lastDialog=dialog;ApplyStyle();
        }
        internal void SetComplete(string value)
        {
            pending=null; pendingFull=null; full=value??string.Empty; shown=full.Length;
            Reflow(true);
        }
        internal string MapWrite(string value)
        {
            if(bypass)return value;
            value=value??string.Empty;
            if(pendingFull!=null && pendingFull.StartsWith(value,StringComparison.Ordinal)) {
                full=pendingFull;Visible=pending;pendingFull=null;pending=null;
            }
            if(full==null || !full.StartsWith(value,StringComparison.Ordinal)) {
                // A different writer owns this value now; never resurrect an old line on resize.
                if(main) {full=null;return value;}
                full=value;
            }
            shown=value.Length;
            if(plan==null)plan=new LatinWordWrap();
            plan.Prepare(Text,full);return plan.Prefix(shown);
        }
        internal void ApplyStyle()
        {
            if(!main || Text==null) return;
            bool chinese=ModSettings.IsChinese;
            int size=lastDialog!=null && lastDialog.Teller=="Monologue"?35:40;
            if(!chinese) { RestoreStyle();return; }
            if(!styled) {
                bestFit=Text.resizeTextForBestFit;fontSize=Text.fontSize;spacing=Text.lineSpacing;
                horizontal=Text.horizontalOverflow;vertical=Text.verticalOverflow;styled=true;
            }
            Text.resizeTextForBestFit=false;Text.fontSize=size;writtenSize=size;
            Text.lineSpacing=1.25f;Text.horizontalOverflow=HorizontalWrapMode.Wrap;Text.verticalOverflow=VerticalWrapMode.Overflow;
        }
        internal void RestoreStyle()
        {
            if(!styled || Text==null)return;
            if(!Text.resizeTextForBestFit)Text.resizeTextForBestFit=bestFit;
            if(Text.fontSize==writtenSize)Text.fontSize=fontSize;
            if(Mathf.Approximately(Text.lineSpacing,1.25f))Text.lineSpacing=spacing;
            if(Text.horizontalOverflow==HorizontalWrapMode.Wrap)Text.horizontalOverflow=horizontal;
            if(Text.verticalOverflow==VerticalWrapMode.Overflow)Text.verticalOverflow=vertical;
            styled=false;
        }
        private void Reflow(bool force)
        {
            if(Text==null || full==null)return;
            if(plan==null)plan=new LatinWordWrap();
            bool changed=plan.Prepare(Text,full);if(!changed && !force)return;
            string value=plan.Prefix(shown);
            if(Text.text!=value)WriteRaw(value);
        }
        private void WriteRaw(string value) { bypass=true;try {Text.text=value;} finally{bypass=false;} }
        private void LateUpdate() { Reflow(false); }
        private void OnDisable() {
            if(main) { full=null;pending=null;pendingFull=null;lastDialog=null;Visible=null;RestoreStyle(); }
        }
        private void OnDestroy() { RestoreStyle();if(plan!=null)plan.Dispose(); }
    }
}