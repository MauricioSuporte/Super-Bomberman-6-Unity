using System.IO;
using System.Linq;
using System.Reflection;
using Mono.CecilX;

namespace Mirror.Weaver
{
    static class Helpers
    {
        // This code is taken from SerializationWeaver
        public static string UnityEngineDllDirectoryName()
        {
            // Unity loads assemblies from streams, so Assembly.Location/CodeBase can be empty.
            return Path.GetDirectoryName(UnityEngine.AssemblyExtension.GetLoadedAssemblyPath(Assembly.GetExecutingAssembly()));
        }

        public static bool IsEditorAssembly(AssemblyDefinition currentAssembly)
        {
            // we want to add the [InitializeOnLoad] attribute if it's available
            // -> usually either 'UnityEditor' or 'UnityEditor.CoreModule'
            return currentAssembly.MainModule.AssemblyReferences.Any(assemblyReference =>
                assemblyReference.Name.StartsWith(nameof(UnityEditor))
            );
        }
    }
}
