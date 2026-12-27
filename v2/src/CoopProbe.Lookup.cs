// Finds a type in an assembly this process has already loaded.
#nullable enable
using System;
using System.Reflection;

namespace CoodszSettingsSync
{
    public static partial class CoopProbe
    {
        /// <summary>Finds a type in the assemblies already loaded in this process.</summary>
        public static Type? FindLoaded(string assemblyName, string typeName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.IsDynamic) continue;
                string? name;
                try { name = assembly.GetName().Name; }
                catch (Exception) { continue; }
                if (!string.Equals(name, assemblyName, StringComparison.Ordinal)) continue;
                try
                {
                    Type? type = assembly.GetType(typeName, false);
                    if (type != null) return type;
                }
                catch (Exception) { }
            }
            return null;
        }
    }
}
