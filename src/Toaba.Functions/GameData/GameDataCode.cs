using System.Reflection;
using System.Runtime.CompilerServices;

namespace Toaba;

// Finds generated game data code, which registers itself in its assembly's module initializer.
internal static class GameDataCode
{
    const string Schema = "GameDataSchema_";
    static readonly string? Runtime = typeof(GameDataSchema).Assembly.GetName().Name;

    /// <summary>
    /// Runs the module initializers of the assemblies holding generated code, among
    /// <paramref name="assemblies"/> and those they reference, unless code is registered already.
    /// </summary>
    public static void RegisterFrom(IEnumerable<Assembly> assemblies)
    {
        if (GameDataSchema.Registered is not null)
            return;
        var users = assemblies.Where(UsesRuntime).ToList();
        foreach (var assembly in users
            .SelectMany(user => user.GetReferencedAssemblies())
            .Select(Load)
            .OfType<Assembly>()
            .Where(UsesRuntime)
            .Concat(users)
            .Distinct()
            .Where(HoldsSchema))
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
    }

    static bool UsesRuntime(Assembly assembly) =>
        !assembly.IsDynamic && assembly.GetReferencedAssemblies().Any(name => name.Name == Runtime);

    static bool HoldsSchema(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes().Any(type => type.Name == Schema);
        }
        catch (ReflectionTypeLoadException error)
        {
            return error.Types.Any(type => type?.Name == Schema);
        }
    }

    static Assembly? Load(AssemblyName name)
    {
        try
        {
            return Assembly.Load(name);
        }
        catch (Exception error) when (error is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            return null;
        }
    }
}
