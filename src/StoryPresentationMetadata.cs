using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using UnityEngine;
namespace LorTextOverrideTest
{
    internal static class StoryPresentationMetadata
    {
        private static readonly HashSet<string> OriginalModelRepairs = new HashSet<string>(StringComparer.Ordinal) {
            "6/8/0/0/23", // Native CN Nikolai portrait typo: 니콜라 -> 니콜라이.
            "1/3/0/0/0",
            "1/3/0/0/1",
            "1/3/0/0/10",
            "1/3/0/0/11",
            "1/3/0/0/12",
            "1/3/0/0/15",
            "1/3/0/0/3",
            "1/3/0/0/4",
            "1/3/0/0/5",
            "1/3/0/0/6",
            "1/3/0/0/7",
            "1000/4/0/0/1",
            "1000/4/0/0/11",
            "1000/4/0/0/12",
            "1000/4/0/0/14",
            "1000/4/0/0/19",
            "1000/4/0/0/7",
            "1000/4/0/0/9",
            "1000/4/2/0/8",
            "1000/4/3/0/0",
            "1000/4/3/0/11",
            "5/2/0/2/0",
            "5/2/0/2/1",
            "5/2/0/2/5",
            "5/3/0/3/100",
            "5/3/0/3/92",
            "5/3/0/3/93",
            "5/3/0/3/96",
            "5/8/0/0/12",
            "5/8/0/0/14",
            "5/8/0/0/18",
            "5/8/0/0/2",
            "5/8/0/0/20",
            "5/8/0/0/21",
            "5/8/0/0/22",
            "5/8/0/0/23",
            "5/8/0/0/27",
            "5/8/0/0/32",
            "5/8/0/0/33",
            "5/8/0/0/35",
            "5/8/0/0/42",
            "5/8/0/0/45",
            "5/8/0/0/47",
            "5/8/0/0/52",
            "5/8/0/0/7",
            "5/8/0/0/8",
            "6/11/0/0/0",
            "6/11/0/0/1",
            "6/11/0/0/10",
            "6/11/0/0/11",
            "6/11/0/0/12",
            "6/11/0/0/13",
            "6/11/0/0/14",
            "6/11/0/0/15",
            "6/11/0/0/16",
            "6/11/0/0/17",
            "6/11/0/0/18",
            "6/11/0/0/19",
            "6/11/0/0/2",
            "6/11/0/0/20",
            "6/11/0/0/21",
            "6/11/0/0/22",
            "6/11/0/0/23",
            "6/11/0/0/24",
            "6/11/0/0/25",
            "6/11/0/0/26",
            "6/11/0/0/27",
            "6/11/0/0/28",
            "6/11/0/0/29",
            "6/11/0/0/3",
            "6/11/0/0/30",
            "6/11/0/0/31",
            "6/11/0/0/32",
            "6/11/0/0/33",
            "6/11/0/0/34",
            "6/11/0/0/35",
            "6/11/0/0/36",
            "6/11/0/0/37",
            "6/11/0/0/38",
            "6/11/0/0/39",
            "6/11/0/0/4",
            "6/11/0/0/40",
            "6/11/0/0/41",
            "6/11/0/0/42",
            "6/11/0/0/43",
            "6/11/0/0/44",
            "6/11/0/0/45",
            "6/11/0/0/46",
            "6/11/0/0/47",
            "6/11/0/0/48",
            "6/11/0/0/5",
            "6/11/0/0/6",
            "6/11/0/0/7",
            "6/11/0/0/8",
            "6/11/0/0/9",
            "6/12/0/0/10",
            "6/12/0/0/12",
            "6/12/0/0/13",
            "6/12/0/0/15",
            "6/12/0/0/16",
            "6/12/0/0/18",
            "6/12/0/0/19",
            "6/12/0/0/21",
            "6/12/0/0/23",
            "6/12/0/0/24",
            "6/12/0/0/25",
            "7/3/0/0/13",
            "7/6/0/0/0",
            "7/6/0/0/1",
            "7/6/0/0/11",
            "7/6/0/0/14",
            "7/6/0/0/20",
            "7/6/0/0/42",
            "7/6/0/0/8",
        };
        // Scoped to one ApplyAll, so normalizing original and translated chapters
        // shares parsing without retaining two extra complete stories across scenes.
        internal sealed class ReferenceChapters
        {
            private readonly Dictionary<int, WorkParser.ScenarioRoot[]> chapters =
                new Dictionary<int, WorkParser.ScenarioRoot[]>();
            private readonly XmlSerializer serializer = new XmlSerializer(typeof(WorkParser.ScenarioRoot));
            internal WorkParser.ScenarioRoot[] Get(int id)
            {
                WorkParser.ScenarioRoot[] result;
                if (chapters.TryGetValue(id, out result)) return result;
                chapters[id] = null;
                var kr = Resources.Load<TextAsset>("Xml/Story/kr/KR_Chapter" + id);
                var cn = Resources.Load<TextAsset>("Xml/Story/cn/CN_Chapter" + id);
                if (kr == null || cn == null) return null;
                using (var krReader = new StringReader(kr.text))
                using (var cnReader = new StringReader(cn.text))
                    result = new[] { (WorkParser.ScenarioRoot)serializer.Deserialize(krReader),
                        (WorkParser.ScenarioRoot)serializer.Deserialize(cnReader) };
                chapters[id] = result;
                return result;
            }
        }

        internal static void NormalizeCurrent(ReferenceChapters references)
        {
            if (!ModSettings.IsChinese || StorySerializer.chapters == null) return;
            foreach (var pair in StorySerializer.chapters) Normalize(pair.Value, false, references);
        }
        internal static void Normalize(WorkParser.ScenarioRoot target, bool ownedTranslation, ReferenceChapters references)
        {
            if (target == null || target.chapter == null) return;
            try {
                var pair = references.Get(target.chapter.ID);
                if (pair != null) Apply(target, pair[0], pair[1], ownedTranslation);
            } catch(Exception ex) { Debug.LogWarning("[LoRStoryMetadata] Skipped chapter repair: " + ex.Message); }
        }
        internal static int Apply(WorkParser.ScenarioRoot target, WorkParser.ScenarioRoot kr, WorkParser.ScenarioRoot cn, bool owned)
        {
            if (!SameShape(target,kr) || !SameShape(target,cn)) return 0;
            int count=0,c=target.chapter.ID;
            for(int g=0;g<target.groups.Count;g++) for(int e=0;e<target.groups[g].episodes.Count;e++)
            for(int p=0;p<target.groups[g].episodes[e].places.Count;p++) {
                var rows=target.groups[g].episodes[e].places[p].dialogs;
                var source=kr.groups[g].episodes[e].places[p].dialogs;
                var official=cn.groups[g].episodes[e].places[p].dialogs;
                for(int d=0;d<rows.Count;d++) {
                    var t=rows[d]; var k=source[d]; var n=official[d];
                    if(t==null || k==null || n==null) continue;
                    if(t.ID!=n.ID && t.ID!=k.ID) continue;
                    string voice=RepairVoice(c,t.Voice);
                    if(voice!=RepairVoice(c,n.Voice) && voice!=k.Voice) continue;
                    // Owned translation files contain prose. Restore only engine metadata,
                    // never Content, Title, ordinary Teller names, intentional shadows or CG.
                    if(owned || (t.Model==n.Model && OriginalModelRepairs.Contains(StoryIdentity.Position(c,g,e,p,d)))) {
                        if(t.Model!=k.Model) { t.Model=k.Model; count++; }
                    }
                    if(voice!=t.Voice) { t.Voice=voice; count++; }
                    int id=StoryIdentity.EffectId(c,g,e,p,d,t.ID);
                    if(id!=t.ID) { t.ID=id; count++; }
                    bool controlScene=(c==100 && g==9 && (e==3 || e==4)) || (c==1000 && g==5 && e>=1 && e<=4);
                    if(controlScene && k.Teller=="Monologue" && t.Teller==n.Teller && t.Teller!=k.Teller) {
                        t.Teller="Monologue"; count++;
                    }
                }
            }
            return count;
        }
        private static string RepairVoice(int chapter,string voice)
        {
            if(voice==null) return null;
            if(chapter==101) for(int i=1;i<=8;i++)
                if(voice=="ch8_Talk_ep1_安吉拉"+i) return "ch8_Talk_ep1_Angela"+i;
            if(chapter==5) foreach(int i in new[]{2,3,6,14,15,16,17})
                if(voice=="ch5_Shi_ep1_Valentin"+i+"-01") return "ch5_Shi_ep1_Valentin"+i;
            return voice;
        }
        private static bool SameShape(WorkParser.ScenarioRoot a,WorkParser.ScenarioRoot b)
        {
            if(a==null || b==null || a.chapter==null || b.chapter==null || a.chapter.ID!=b.chapter.ID ||
                a.groups==null || b.groups==null || a.groups.Count!=b.groups.Count) return false;
            for(int g=0;g<a.groups.Count;g++) {
                if(a.groups[g]==null || b.groups[g]==null || a.groups[g].episodes==null || b.groups[g].episodes==null ||
                    a.groups[g].episodes.Count!=b.groups[g].episodes.Count) return false;
                for(int e=0;e<a.groups[g].episodes.Count;e++) {
                    var x=a.groups[g].episodes[e];var y=b.groups[g].episodes[e];
                    if(x==null || y==null || x.places==null || y.places==null || x.places.Count!=y.places.Count) return false;
                    for(int p=0;p<x.places.Count;p++) if(x.places[p]==null || y.places[p]==null ||
                        x.places[p].dialogs==null || y.places[p].dialogs==null || x.places[p].dialogs.Count!=y.places[p].dialogs.Count) return false;
                }
            }
            return true;
        }
    }
}
