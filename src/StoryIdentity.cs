using System;
using System.Collections.Generic;
namespace LorTextOverrideTest
{
    // Confirmed native numbering differences, matched by position and original ID.
    // Shared by the live weak-key map and the independent F6 resource index.
    internal static class StoryIdentity
    {
        private static readonly Dictionary<string,int> Ids = new Dictionary<string,int>(StringComparer.Ordinal) {
            {"1000/4/2/0/7/4", 7},
            {"6/12/1/0/0/187", 0},
            {"6/12/1/0/1/188", 1},
            {"6/12/1/0/10/197", 10},
            {"6/12/1/0/11/198", 11},
            {"6/12/1/0/12/199", 12},
            {"6/12/1/0/13/200", 13},
            {"6/12/1/0/14/201", 14},
            {"6/12/1/0/15/202", 15},
            {"6/12/1/0/16/203", 16},
            {"6/12/1/0/17/204", 17},
            {"6/12/1/0/18/205", 18},
            {"6/12/1/0/19/206", 19},
            {"6/12/1/0/2/189", 2},
            {"6/12/1/0/20/207", 20},
            {"6/12/1/0/21/208", 21},
            {"6/12/1/0/22/209", 22},
            {"6/12/1/0/23/210", 23},
            {"6/12/1/0/24/211", 24},
            {"6/12/1/0/25/212", 25},
            {"6/12/1/0/26/213", 26},
            {"6/12/1/0/27/214", 27},
            {"6/12/1/0/28/215", 28},
            {"6/12/1/0/29/216", 29},
            {"6/12/1/0/3/190", 3},
            {"6/12/1/0/4/191", 4},
            {"6/12/1/0/5/192", 5},
            {"6/12/1/0/6/193", 6},
            {"6/12/1/0/7/194", 7},
            {"6/12/1/0/8/195", 8},
            {"6/12/1/0/9/196", 9},
            {"6/3/0/2/0/120", 125},
            {"6/3/0/2/1/121", 126},
            {"6/3/0/2/10/130", 135},
            {"6/3/0/2/11/131", 136},
            {"6/3/0/2/12/132", 137},
            {"6/3/0/2/13/133", 138},
            {"6/3/0/2/14/134", 139},
            {"6/3/0/2/15/135", 140},
            {"6/3/0/2/16/136", 141},
            {"6/3/0/2/17/137", 142},
            {"6/3/0/2/18/138", 143},
            {"6/3/0/2/19/139", 144},
            {"6/3/0/2/2/122", 127},
            {"6/3/0/2/20/140", 145},
            {"6/3/0/2/21/141", 146},
            {"6/3/0/2/22/142", 147},
            {"6/3/0/2/23/143", 148},
            {"6/3/0/2/24/144", 149},
            {"6/3/0/2/3/123", 128},
            {"6/3/0/2/4/124", 129},
            {"6/3/0/2/5/125", 130},
            {"6/3/0/2/6/126", 131},
            {"6/3/0/2/7/127", 132},
            {"6/3/0/2/8/128", 133},
            {"6/3/0/2/9/129", 134},
            {"7/6/1/1/42/43", 44},
            {"7/6/1/1/43/44", 45},
            {"7/6/1/1/44/45", 46},
            {"7/6/1/1/45/46", 47},
            {"7/6/1/1/46/47", 48},
        };
        internal static string Position(int c,int g,int e,int p,int d) { return c+"/"+g+"/"+e+"/"+p+"/"+d; }
        internal static string Key(int c,int g,int e,int p,int d,int id) {
            string pos=Position(c,g,e,p,d); int corrected;
            return pos+"/"+(Ids.TryGetValue(pos+"/"+id,out corrected)?corrected:id);
        }
        internal static int EffectId(int c,int g,int e,int p,int d,int id) {
            // Only the two confirmed CN effect-ID defects are repaired in live data.
            int corrected;
            return ((c==6 && g==12 && e==1) || (c==1000 && g==4 && e==2)) &&
                Ids.TryGetValue(Position(c,g,e,p,d)+"/"+id,out corrected) ? corrected : id;
        }
    }
}
