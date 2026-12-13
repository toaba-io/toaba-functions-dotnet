using System.Reflection;
using System.Text.Json;
using Toaba.Functions.Hosting;

// args: [describe] the assembly, a file listing its references, and the file to write: functions.json,
// or with describe the description of the functions for a game's generated code.
var (describe, paths) = args is ["describe", .. var rest] ? (true, rest) : (false, args);
using var context = new MetadataLoadContext(new PathAssemblyResolver(File.ReadAllLines(paths[1]).Append(paths[0])));
var functions = context.LoadFromAssemblyPath(paths[0]).GetExportedTypes()
    .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
    .Select(method => (Method: method, Route: Description.Attribute(method, "Toaba.Functions.FunctionAttribute")!))
    .Where(function => function.Route is not null)
    .OrderBy(function => function.Route, StringComparer.Ordinal)
    .ToList();
if (describe)
    return Description.Write(functions, paths[2]);

File.WriteAllText(paths[2], JsonSerializer.Serialize(new { format = 1, level = HostedBinding.Level, functions = functions.Select(function => function.Route) }) + "\n");
return 0;
