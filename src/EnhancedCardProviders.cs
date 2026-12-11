using System;
using System.Collections.Generic;
using System.Reflection;

namespace LorTextOverrideTest
{
    internal static class EnhancedCardProviders
    {
        internal static Type[] FindTypes(string fullName)
        {
            var types = new List<Type>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "BattleCardEnhancedView") continue;
                try
                {
                    Type type = assembly.GetType(fullName, false, false);
                    if (type != null && !types.Contains(type)) types.Add(type);
                }
                catch (Exception) { /* An incomplete optional provider must not hide another version. */ }
            }
            return types.ToArray();
        }
    }
}
