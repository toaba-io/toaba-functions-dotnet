using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Toaba.Functions.Hosting;

// The functions a game can call and the types they take and return, for the game's generated code.
// Names are as the host's JSON writes them: snake_case unless [JsonPropertyName] says otherwise.
static class Description
{
    public static int Write(List<(MethodInfo Method, string Route)> functions, string outputPath)
    {
        var reader = new Reader();
        var raw = functions.ToLookup(function => Raw(function.Method));
        var described = raw[false].Select(function => reader.Function(function.Method, function.Route)).ToList();
        if (reader.Errors.Count > 0)
        {
            foreach (var error in reader.Errors)
                Console.Error.WriteLine($"error : {error}");
            return 1;
        }

        var description = new JsonObject
        {
            ["format"] = 1,
            ["functions"] = new JsonArray([.. described]),
            ["types"] = new JsonObject(reader.Types.OrderBy(type => type.Key, StringComparer.Ordinal)
                .Select(type => KeyValuePair.Create(type.Key, (JsonNode?)type.Value))),
            ["raw"] = new JsonArray([.. raw[true].Select(function => JsonValue.Create(function.Route))]),
        };
        File.WriteAllText(outputPath, description.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        return 0;
    }

    public static string? Attribute(MemberInfo member, string attribute) =>
        Data(member, attribute)?.ConstructorArguments[0].Value as string;

    static CustomAttributeData? Data(MemberInfo member, string attribute) =>
        member.GetCustomAttributesData().FirstOrDefault(data => data.AttributeType.FullName == attribute);

    // Functions that answer HTTP themselves, which a game doesn't call through generated code.
    static bool Raw(MethodInfo method) =>
        method.GetParameters().Any(parameter => parameter.ParameterType.FullName == "Microsoft.AspNetCore.Http.HttpContext")
        || Unwrapped(method.ReturnType) is var returns && (returns.FullName == "Microsoft.AspNetCore.Http.IResult"
            || returns.GetInterfaces().Any(contract => contract.FullName == "Microsoft.AspNetCore.Http.IResult"));

    static Type Unwrapped(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition().FullName is "System.Threading.Tasks.Task`1" or "System.Threading.Tasks.ValueTask`1"
            ? type.GetGenericArguments()[0]
            : type;

    sealed class Reader
    {
        readonly NullabilityInfoContext nullability = new();

        public HashSet<string> Errors { get; } = [];

        public Dictionary<string, JsonObject> Types { get; } = [];

        public JsonObject Function(MethodInfo method, string route)
        {
            var where = $"{method.DeclaringType!.Name}.{method.Name}";
            // The host takes only whole {name} segments.
            var segments = route.Split('/')
                .Where(segment => segment.StartsWith('{'))
                .Select(segment => segment[1..^1])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var returns = Unwrapped(method.ReturnType);
            if (!method.IsStatic && method.DeclaringType.GetConstructors().Any(HostedBinding.TakesState))
                Errors.Add($"{where}: {method.DeclaringType.Name} takes PlayerState in its constructor. Take it as a parameter of the function.");
            return new JsonObject
            {
                ["route"] = route,
                ["namespace"] = method.DeclaringType.Namespace,
                ["class"] = Name(method.DeclaringType),
                ["method"] = method.Name,
                ["parameters"] = new JsonArray([.. method.GetParameters()
                    .Where(parameter => !HostedBinding.Filled(parameter.ParameterType, parameter.GetCustomAttributesData().Select(data => data.AttributeType)))
                    .Select(parameter => Parameter(parameter, segments, where))]),
                ["state"] = HostedBinding.TakesState(method),
                ["returns"] = returns.FullName is "System.Void" or "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask"
                    ? null
                    : Type(returns, Returned(method), $"{where}'s result"),
            };
        }

        JsonObject Parameter(ParameterInfo parameter, HashSet<string> segments, string where)
        {
            var info = nullability.Create(parameter);
            return new JsonObject
            {
                ["name"] = parameter.Name,
                ["field"] = Field(parameter.Name!),
                ["route"] = segments.Contains(parameter.Name!),
                ["optional"] = parameter.HasDefaultValue || info.ReadState == NullabilityState.Nullable,
                ["type"] = Type(parameter.ParameterType, info, $"{where}'s {parameter.Name}"),
            };
        }

        NullabilityInfo Returned(MethodInfo method)
        {
            var info = nullability.Create(method.ReturnParameter);
            return info.GenericTypeArguments is [var inner] && method.ReturnType.IsGenericType ? inner : info;
        }

        JsonObject Type(Type type, NullabilityInfo info, string where)
        {
            var node = Kind(Nullable.GetUnderlyingType(type) ?? type, info, where);
            if (info.ReadState == NullabilityState.Nullable)
                node["nullable"] = true;
            return node;
        }

        JsonObject Kind(Type type, NullabilityInfo info, string where)
        {
            if (Builtin(type.FullName) is { } builtin)
                return new JsonObject { ["kind"] = builtin };
            if (type.IsArray)
                return new JsonObject { ["kind"] = "list", ["item"] = Type(type.GetElementType()!, info.ElementType!, where) };
            if (type.IsGenericType)
            {
                var arguments = type.GetGenericArguments();
                var name = type.GetGenericTypeDefinition().FullName;
                if (Lists.Contains(name))
                    return new JsonObject { ["kind"] = "list", ["item"] = Type(arguments[0], info.GenericTypeArguments[0], where) };
                if (Maps.Contains(name) && arguments[0].FullName == "System.String")
                    return new JsonObject { ["kind"] = "map", ["value"] = Type(arguments[1], info.GenericTypeArguments[1], where) };
            }
            if (GameData(type))
                return Refused(where, $"{type.Name} is game data, which the game has already: pass its number or key");
            if (Bases(type).Prepend(type).Any(base_ => base_.FullName == "Toaba.PlayerData"))
                return Refused(where, $"{type.Name} is player data, which the game reads through its state: pass the record's Key");
            if (Unmodeled(type) is { } attribute)
                return Refused(where, $"{Display(type)} uses [{attribute}], which a game's copy of it can't follow");
            if (type.IsEnum)
                return Reference(type, () => Enum(type));
            if (!type.IsGenericType && !type.IsAbstract && !type.IsInterface && type.Namespace?.Split('.')[0] is not ("System" or "Microsoft" or "Toaba"))
                return Reference(type, () => Object(type));
            return Refused(where, $"{Display(type)} can't be sent to or from a game. Use strings, numbers, lists, string-keyed dictionaries, enums or your own classes");
        }

        JsonObject Refused(string where, string why)
        {
            Errors.Add($"{where}: {why}.");
            return [];
        }

        JsonObject Reference(Type type, Func<JsonObject> describe)
        {
            var name = FullName(type);
            if (Types.TryAdd(name, [])) // a type that refers to itself finds this
                Types[name] = describe();
            return new JsonObject { ["kind"] = "type", ["name"] = name };
        }

        static JsonObject Enum(Type type) => new()
        {
            ["namespace"] = type.Namespace,
            ["name"] = Name(type),
            ["kind"] = "enum",
            ["values"] = new JsonArray([.. type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => new JsonObject
            {
                ["name"] = field.Name,
                ["value"] = JsonValue.Create(Convert.ToInt64(field.GetRawConstantValue())),
            })]),
        };

        JsonObject Object(Type type) => new()
        {
            ["namespace"] = type.Namespace,
            ["name"] = Name(type),
            ["kind"] = "object",
            ["fields"] = new JsonArray([.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0 && !Ignored(property))
                .Select(property => new JsonObject
                {
                    ["name"] = property.Name,
                    ["field"] = Attribute(property, "System.Text.Json.Serialization.JsonPropertyNameAttribute") ?? Field(property.Name),
                    ["type"] = Type(property.PropertyType, nullability.Create(property), $"{Name(type)}.{property.Name}"),
                })]),
        };

        // [JsonIgnore] with a condition, such as WhenWritingNull, still writes the property.
        static bool Ignored(PropertyInfo property) =>
            Data(property, "System.Text.Json.Serialization.JsonIgnoreAttribute") is { } ignore
            && ignore.NamedArguments.All(argument => argument.MemberName != "Condition" || (int)argument.TypedValue.Value! == 1);

        // JSON attributes that change the shape in ways a game's copy can't follow.
        static string? Unmodeled(Type type) =>
            type.GetCustomAttributesData()
                .Concat(type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SelectMany(member => member.GetCustomAttributesData()))
                .Select(data => data.AttributeType.FullName)
                .FirstOrDefault(name => name is "System.Text.Json.Serialization.JsonConverterAttribute" or "System.Text.Json.Serialization.JsonIncludeAttribute"
                    or "System.Text.Json.Serialization.JsonExtensionDataAttribute" or "System.Text.Json.Serialization.JsonPolymorphicAttribute"
                    or "System.Text.Json.Serialization.JsonDerivedTypeAttribute")
                ?.Split('.')[^1].Replace("Attribute", "");

        static bool GameData(Type type) =>
            (type.IsGenericType && type.GetGenericTypeDefinition().FullName == "Toaba.Ref`1")
            || Bases(type).Any(base_ => base_.FullName is "Toaba.GameDataDocument" or "Toaba.GameDataSingleton" or "Toaba.GameDataComponent");

        static IEnumerable<Type> Bases(Type type)
        {
            for (var base_ = type.BaseType; base_ is not null; base_ = base_.BaseType)
                yield return base_;
        }

        static string? Builtin(string? name) => name switch
        {
            "System.String" => "string",
            "System.Boolean" => "bool",
            "System.Int32" => "int",
            "System.Int64" => "long",
            "System.Single" => "float",
            "System.Double" => "double",
            "System.Decimal" => "decimal",
            "System.Guid" => "guid",
            "System.DateTime" => "date_time",
            "System.DateTimeOffset" => "date_time_offset",
            "System.TimeSpan" => "time_span",
            _ => null,
        };

        static readonly HashSet<string?> Lists =
        [
            "System.Collections.Generic.List`1", "System.Collections.Generic.IList`1", "System.Collections.Generic.IReadOnlyList`1",
            "System.Collections.Generic.ICollection`1", "System.Collections.Generic.IReadOnlyCollection`1", "System.Collections.Generic.IEnumerable`1",
        ];

        static readonly HashSet<string?> Maps =
        [
            "System.Collections.Generic.Dictionary`2", "System.Collections.Generic.IDictionary`2", "System.Collections.Generic.IReadOnlyDictionary`2",
        ];
    }

    static string Display(Type type) =>
        type.IsGenericType ? $"{type.Name[..type.Name.IndexOf('`')]}<{string.Join(", ", type.GetGenericArguments().Select(Display))}>" : type.Name;

    static string FullName(Type type) => type.FullName!.Replace('+', '.');

    static string Name(Type type) => type.Namespace is { } space ? FullName(type)[(space.Length + 1)..] : FullName(type);

    static string Field(string name) => JsonNamingPolicy.SnakeCaseLower.ConvertName(name);
}
