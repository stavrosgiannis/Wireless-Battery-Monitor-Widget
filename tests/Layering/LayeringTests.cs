using System.Reflection;
using System.Reflection.Emit;
using Wireless_Battery_Monitor_Widget.Core;
using Wireless_Battery_Monitor_Widget.Services.Diagnostics;

namespace Wireless_Battery_Monitor_Widget.Tests.Layering;

/// <summary>
/// The layering rules of ARCHITECTURE.md ("Layers and rules"), checked on the compiled library. The project
/// split already keeps WinUI out (the library has no reference to it); these tests keep it that way and check
/// the namespace rules inside the library, which no compiler enforces. A reference is any type a library type
/// names: in its signatures (base type, interfaces, fields, properties, events, parameters, return types) or in
/// its method bodies (the IL's type, method and field tokens; lambdas and async methods are nested types, so
/// they count for the type that contains them).
/// </summary>
public class LayeringTests
{
    private const string Root = "Wireless_Battery_Monitor_Widget";

    private static readonly Assembly Library = typeof(BatteryMonitor).Assembly;

    /// <summary>
    /// What the library may reference: the BCL, the Windows Runtime projection and nothing else. Not the
    /// Windows App SDK (Microsoft.WinUI, Microsoft.Windows.AppNotifications / AppLifecycle /
    /// ApplicationModel.Resources ..., Microsoft.WindowsAppRuntime.*) or WinUIEx: that is the app's.
    /// A new package for the library is a decision; add it here on purpose.
    /// </summary>
    private static readonly string[] AllowedAssemblyPrefixes =
        ["System", "Microsoft.Win32", "Microsoft.Windows.SDK.NET", "WinRT.Runtime", "netstandard", "mscorlib"];

    [Fact]
    public void Library_references_no_WinUI_or_Windows_App_SDK_assembly()
    {
        var references = Library.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        Assert.Contains("Microsoft.Windows.SDK.NET", references); // the check below is not vacuous
        Assert.All(references, name => Assert.True(
            AllowedAssemblyPrefixes.Any(p => name == p || name.StartsWith(p + ".", StringComparison.Ordinal)),
            $"The library references {name}; WinUI and the Windows App SDK belong to the app (src/)."));
    }

    [Fact]
    public void Library_types_name_no_Microsoft_UI_or_Windows_App_SDK_type()
    {
        var offending = AllReferences()
            .Where(r => r.Target.Namespace is { } ns
                && (IsIn(ns, "Microsoft.UI") || IsIn(ns, "Microsoft.Windows") || IsIn(ns, "WinUIEx")))
            .ToList();

        Assert.True(offending.Count == 0, Describe(offending));
    }

    [Fact]
    public void Core_references_no_other_namespace_of_the_app()
    {
        var offending = AllReferences()
            .Where(r => IsIn(r.Source, $"{Root}.Core") && IsApp(r.Target) && !IsIn(r.Target.Namespace!, $"{Root}.Core"))
            .ToList();

        Assert.True(offending.Count == 0, Describe(offending));
    }

    [Fact]
    public void Infrastructure_references_only_Core()
    {
        var offending = AllReferences()
            .Where(r => IsIn(r.Source, $"{Root}.Infrastructure") && IsApp(r.Target)
                && !IsIn(r.Target.Namespace!, $"{Root}.Infrastructure") && !IsIn(r.Target.Namespace!, $"{Root}.Core"))
            .ToList();

        Assert.True(offending.Count == 0, Describe(offending));
    }

    /// <summary>A provider uses Core, Infrastructure, its own folder and the shared HidProtocols reader; never another vendor, Services, Catalog or UI.</summary>
    [Fact]
    public void Providers_reference_only_Core_Infrastructure_their_own_folder_and_HidProtocols()
    {
        var offending = AllReferences()
            .Where(r => IsIn(r.Source, $"{Root}.Providers") && IsApp(r.Target))
            .Where(r =>
            {
                string target = r.Target.Namespace!;
                return !IsIn(target, $"{Root}.Core") && !IsIn(target, $"{Root}.Infrastructure")
                    && !IsIn(target, $"{Root}.Providers.HidProtocols") && !IsIn(target, ProviderFolder(r.Source));
            })
            .ToList();

        Assert.True(offending.Count == 0, Describe(offending));
    }

    [Fact]
    public void Nothing_outside_UI_references_UI()
    {
        var offending = AllReferences()
            .Where(r => !IsIn(r.Source, $"{Root}.UI") && IsApp(r.Target) && IsIn(r.Target.Namespace!, $"{Root}.UI"))
            .ToList();

        Assert.True(offending.Count == 0, Describe(offending));
    }

    /// <summary>Guards the scanner itself: a reference only made inside an (async) method body is found.</summary>
    [Fact]
    public void Scanner_sees_references_inside_method_bodies()
    {
        var targets = AllReferences()
            .Where(r => r.SourceType == typeof(BatteryQueryTest) || IsNestedIn(r.SourceType, typeof(BatteryQueryTest)))
            .Select(r => r.Target.FullName)
            .ToHashSet();

        Assert.Contains($"{Root}.Catalog.DeviceCatalog", targets);
        Assert.Contains($"{Root}.Providers.HidProtocols.HidProtocolReader", targets);
    }

    private sealed record Reference(Type SourceType, Type Target)
    {
        public string Source => SourceType.Namespace ?? "";
    }

    private static IReadOnlyList<Reference>? s_references;

    private static IReadOnlyList<Reference> AllReferences() => s_references ??=
    [
        .. Library.GetTypes()
            .Where(t => t.Namespace is not null) // <PrivateImplementationDetails> and the like
            .SelectMany(t => ReferencedTypes(t).SelectMany(Expand).Distinct().Select(target => new Reference(t, target))),
    ];

    private static bool IsIn(string ns, string prefix) =>
        ns == prefix || ns.StartsWith(prefix + ".", StringComparison.Ordinal);

    private static bool IsApp(Type type) => type.Namespace is { } ns && IsIn(ns, Root) && type.Assembly == Library;

    private static bool IsNestedIn(Type type, Type outer) =>
        type.DeclaringType is { } declaring && (declaring == outer || IsNestedIn(declaring, outer));

    /// <summary>"…Providers.Logitech" for any type in or below Providers/Logitech.</summary>
    private static string ProviderFolder(string ns)
    {
        string[] parts = ns.Split('.');
        int i = Array.IndexOf(parts, "Providers");
        return string.Join('.', parts.Take(Math.Min(parts.Length, i + 2)));
    }

    private static string Describe(IEnumerable<Reference> references) =>
        "Layering violations:\n" + string.Join('\n', references
            .Select(r => $"  {r.SourceType.FullName} -> {r.Target.FullName}")
            .Distinct()
            .Order(StringComparer.Ordinal));

    /// <summary>The type itself, its element type and its generic arguments, recursively.</summary>
    private static IEnumerable<Type> Expand(Type type)
    {
        if (type.IsGenericParameter) yield break;
        if (type.HasElementType)
        {
            foreach (var t in Expand(type.GetElementType()!)) yield return t;
            yield break;
        }
        yield return type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        if (type.IsGenericType)
            foreach (var argument in type.GetGenericArguments())
                foreach (var t in Expand(argument)) yield return t;
    }

    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static IEnumerable<Type> ReferencedTypes(Type type)
    {
        if (type.BaseType is { } baseType) yield return baseType;
        foreach (var i in type.GetInterfaces()) yield return i;
        foreach (var field in type.GetFields(Declared)) yield return field.FieldType;
        foreach (var property in type.GetProperties(Declared)) yield return property.PropertyType;
        foreach (var e in type.GetEvents(Declared)) if (e.EventHandlerType is { } handler) yield return handler;
        foreach (var method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
        {
            if (method is MethodInfo info) yield return info.ReturnType;
            foreach (var parameter in method.GetParameters()) yield return parameter.ParameterType;
            foreach (var t in TypesInBody(method)) yield return t;
        }
    }

    private static readonly Dictionary<ushort, OpCode> OpCodesByValue = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(op => (ushort)op.Value);

    /// <summary>Locals and every type, method or field token of the method's IL.</summary>
    private static IEnumerable<Type> TypesInBody(MethodBase method)
    {
        MethodBody? body;
        try { body = method.GetMethodBody(); }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException) { yield break; }
        if (body?.GetILAsByteArray() is not { } il) yield break;

        foreach (var local in body.LocalVariables) yield return local.LocalType;

        Type[]? typeArguments = method.DeclaringType is { IsGenericType: true } d ? d.GetGenericArguments() : null;
        Type[]? methodArguments = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;
        int i = 0;
        while (i < il.Length)
        {
            OpCode op = il[i] == 0xFE ? OpCodesByValue[(ushort)(0xFE00 | il[i + 1])] : OpCodesByValue[il[i]];
            i += op.Size;
            switch (op.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8 or OperandType.InlineR:
                    i += 8;
                    break;
                case OperandType.InlineSwitch:
                    i += 4 + 4 * BitConverter.ToInt32(il, i);
                    break;
                case OperandType.InlineType or OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineTok:
                    foreach (var t in Resolve(method.Module, BitConverter.ToInt32(il, i), typeArguments, methodArguments))
                        yield return t;
                    i += 4;
                    break;
                default: // InlineBrTarget, InlineI, InlineSig, InlineString, ShortInlineR
                    i += 4;
                    break;
            }
        }
    }

    private static IEnumerable<Type> Resolve(Module module, int token, Type[]? typeArguments, Type[]? methodArguments)
    {
        MemberInfo member;
        try
        {
            member = module.ResolveMember(token, typeArguments, methodArguments)!;
        }
        catch (Exception ex) when (ex is ArgumentException or TypeLoadException or FileNotFoundException
                                       or BadImageFormatException or MissingMemberException)
        {
            // A member of another assembly that can't be loaded here: not one of the library's own types.
            return [];
        }
        Type?[] types = member switch
        {
            Type type => [type],
            FieldInfo field => [field.DeclaringType, field.FieldType],
            MethodInfo m => [m.DeclaringType, m.ReturnType, .. m.GetParameters().Select(p => p.ParameterType),
                             .. m.IsGenericMethod ? m.GetGenericArguments() : []],
            ConstructorInfo c => [c.DeclaringType, .. c.GetParameters().Select(p => p.ParameterType)],
            _ => [member.DeclaringType],
        };
        return types.OfType<Type>(); // global functions have no declaring type
    }
}
