using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
namespace LorTextOverrideTest
{
    // Only the game's own fixed keyword slots. Retain native shrinking when
    // screen space cannot accommodate the preferred body height.
    public sealed class ChineseKeywordLayout : MonoBehaviour
    {
        [Serializable] private sealed class Row {
            [SerializeField] internal RectTransform Root,Body,Title;
            [SerializeField] internal TMP_Text Text;
            [SerializeField] internal Vector2 RootSize,BodySize,RootPos,TitlePos;
            [SerializeField] internal Vector2 WrittenRootSize,WrittenBodySize,WrittenRootPos,WrittenTitlePos;
            [SerializeField] internal float Extra;
            [SerializeField] internal bool Written;
            internal string LastText; internal float LastWidth,LastMax; internal TMP_FontAsset LastFont; internal bool LastActive;
        }
        [SerializeField] private List<Row> rows=new List<Row>();
        private readonly Vector3[] corners=new Vector3[4];
        private bool dirty=true, chinese;
        private int screenWidth,screenHeight;
        private Rect lastCanvas;
        private Vector3 lastPosition,lastScale;
        internal void Refresh() { dirty=true; Reflow(); }
        private void Capture()
        {
            if(rows.Count!=0)return;
            var list=GetComponent<KeywordListUI>();if(list==null)return;
            var slots=AccessTools.Field(typeof(KeywordListUI),"keywordList").GetValue(list) as KeywordUI[];
            if(slots==null)return;
            foreach(var slot in slots) {
                if(slot==null)continue;
                var body=AccessTools.Field(typeof(KeywordUI),"KeywordDescText").GetValue(slot) as TMP_Text;
                var title=AccessTools.Field(typeof(KeywordUI),"KeywordNameText").GetValue(slot) as TMP_Text;
                var rect=slot.transform as RectTransform;
                if(body==null || title==null || rect==null)continue;
                rows.Add(new Row {Root=rect,Body=body.rectTransform,Title=title.rectTransform,Text=body,
                    RootSize=rect.sizeDelta,BodySize=body.rectTransform.sizeDelta,RootPos=rect.anchoredPosition,TitlePos=title.rectTransform.anchoredPosition});
            }
        }
        private void Restore()
        {
            foreach(var r in rows) if(r.Written && r.Root!=null && r.Body!=null && r.Title!=null) {
                if(r.Root.sizeDelta==r.WrittenRootSize)r.Root.sizeDelta=r.RootSize;
                if(r.Body.sizeDelta==r.WrittenBodySize)r.Body.sizeDelta=r.BodySize;
                if(r.Root.anchoredPosition==r.WrittenRootPos)r.Root.anchoredPosition=r.RootPos;
                if(r.Title.anchoredPosition==r.WrittenTitlePos)r.Title.anchoredPosition=r.TitlePos;
                r.Written=false;
            }
        }
        private void Reflow()
        {
            Capture();if(rows.Count==0)return;
            bool cn=ModSettings.IsChinese;
            var canvas=GetComponentInParent<Canvas>();
            if(canvas==null)return;
            var canvasRect=canvas.rootCanvas.transform as RectTransform;if(canvasRect==null)return;
            foreach(var r in rows) if(r.Root!=null && r.Text!=null) {
                bool active=r.Root.gameObject.activeSelf;float width=r.Body.rect.width;
                if(r.LastActive!=active || r.LastText!=r.Text.text || r.LastWidth!=width || r.LastMax!=r.Text.fontSizeMax || r.LastFont!=r.Text.font)dirty=true;
                r.LastActive=active;r.LastText=r.Text.text;r.LastWidth=width;r.LastMax=r.Text.fontSizeMax;r.LastFont=r.Text.font;
            }
            Vector3 position=transform.position, worldScale=transform.lossyScale;
            if(!dirty && chinese==cn && screenWidth==Screen.width && screenHeight==Screen.height && lastCanvas==canvasRect.rect && lastPosition==position && lastScale==worldScale)return;
            dirty=false;chinese=cn;screenWidth=Screen.width;screenHeight=Screen.height;lastCanvas=canvasRect.rect;lastPosition=position;lastScale=worldScale;
            Restore();if(!cn)return;
            float scale=Mathf.Abs(canvasRect.InverseTransformVector(transform.TransformVector(Vector3.up)).y);
            if(scale<=.0001f)return;
            float top=float.NegativeInfinity,bottom=float.PositiveInfinity,totalExtra=0;
            foreach(var r in rows) {
                r.Extra=0;if(r.Root==null || !r.Root.gameObject.activeSelf)continue;
                r.Root.GetWorldCorners(corners);
                for(int i=0;i<4;i++) {float y=canvasRect.InverseTransformPoint(corners[i]).y;top=Mathf.Max(top,y);bottom=Mathf.Min(bottom,y);}
                if(!r.Text.enableAutoSizing)continue;
                float preferred=r.Text.GetPreferredValues(r.Text.text,r.Body.rect.width,float.PositiveInfinity).y;
                r.Extra=Mathf.Max(0,Mathf.Ceil(preferred+4-r.Body.rect.height));totalExtra+=r.Extra;
            }
            if(float.IsInfinity(top))return;
            float budget=Mathf.Max(0,(canvasRect.rect.height-32-(top-bottom))/scale);
            float factor=totalExtra>0?Mathf.Min(1,budget/totalExtra):0;
            float added=0;
            foreach(var r in rows) {
                if(r.Root==null || !r.Root.gameObject.activeSelf)continue;
                float extra=r.Extra*factor;
                r.WrittenRootSize=r.RootSize+new Vector2(0,extra);
                r.WrittenBodySize=r.BodySize+new Vector2(0,extra);
                r.WrittenTitlePos=r.TitlePos+new Vector2(0,extra*.5f);
                r.WrittenRootPos=r.RootPos-new Vector2(0,added+extra*.5f);
                r.Root.sizeDelta=r.WrittenRootSize;r.Body.sizeDelta=r.WrittenBodySize;
                r.Title.anchoredPosition=r.WrittenTitlePos;r.Root.anchoredPosition=r.WrittenRootPos;
                r.Written=true;added+=extra;
            }
            // Shift slots together, keeping the card itself and native mouse/controller anchors intact.
            float lower=bottom-added*scale;
            float offset=Mathf.Max(0,canvasRect.rect.yMin+16-lower);
            offset=Mathf.Min(offset,Mathf.Max(0,canvasRect.rect.yMax-16-top));
            if(top>canvasRect.rect.yMax-16)offset=canvasRect.rect.yMax-16-top;
            foreach(var r in rows)if(r.Written) {r.WrittenRootPos+=new Vector2(0,offset/scale);r.Root.anchoredPosition=r.WrittenRootPos;}
        }
        private void OnEnable(){dirty=true;}
        private void LateUpdate(){Reflow();}
        private void OnDestroy(){Restore();}
    }
}