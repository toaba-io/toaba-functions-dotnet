using System.ComponentModel;
using System.Reflection;

namespace Toaba.Functions.Hosting;

/// <summary>For the server that runs functions. Not for functions or their tests; may change in any release.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class HostedBinding
{
    /// <summary>The level of this release, raised by any release that adds something a function can use.</summary>
    public const int Level = 1;

    // By name, so the tool describing functions for a game, which reads types that aren't loaded,
    // agrees with the server. Functions register no services of their own, so these are all of them;
    // [FromServices] asks for any other.
    static readonly HashSet<string> Types =
    [
        "Microsoft.AspNetCore.Http.HttpContext",
        "System.Threading.CancellationToken",
        "Toaba.Functions.FunctionContext",
        "Toaba.Functions.PlayerState",
        "System.IServiceProvider",
        "Microsoft.Extensions.Logging.ILoggerFactory",
        "Microsoft.Extensions.Configuration.IConfiguration",
        "Microsoft.Extensions.Hosting.IHostEnvironment",
        "Microsoft.AspNetCore.Hosting.IWebHostEnvironment",
        "Microsoft.AspNetCore.Http.IHttpContextAccessor",
    ];

    /// <summary>Whether the method or constructor takes the player's state.</summary>
    public static bool TakesState(MethodBase method) =>
        method.GetParameters().Any(parameter => parameter.ParameterType.FullName == "Toaba.Functions.PlayerState");

    /// <summary>Whether the server fills in a parameter of this type with these attributes rather than reading it from the call.</summary>
    public static bool Filled(Type type, IEnumerable<Type> attributes) =>
        Types.Contains(type.FullName ?? "")
        || (type.IsGenericType && type.GetGenericTypeDefinition().FullName == "Microsoft.Extensions.Logging.ILogger`1")
        || attributes.Any(attribute => attribute.GetInterfaces().Any(contract => contract.FullName == "Microsoft.AspNetCore.Http.Metadata.IFromServiceMetadata"));
}
