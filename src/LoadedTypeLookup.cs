using System;
using System.Reflection;

namespace LoRTextSupport
{
    // All callers supply a full type name. Ask each loaded assembly directly;
    // AccessTools.TypeByName also enumerates every type (twice on a miss).
    // No negative cache: a dependency loaded later must remain discoverable.
    internal static class LoadedTypeLookup
    {
        internal static Type Find(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type type = assembly.GetType(fullName, false, false);
                    if (type != null) return type;
                }
                catch (Exception)
                {
                    // An unrelated optional assembly with missing dependencies
                    // must not prevent looking in the remaining assemblies.
                }
            }
            return null;
        }
    }
}
