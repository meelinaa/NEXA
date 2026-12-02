using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NEXA.Application.Gestures;
using NEXA.Domain.Gestures;
using NEXA.Infrastructure.Vision;
using NEXA.Presentation.Overlays;
using OpenCvSharp;
using Xunit;

namespace NEXA.Tests.Architecture;

/// <summary>
/// Makes sure that each layer only depends on what it is allowed to use.
/// </summary>
public class ArchitectureTests
{
    private const BindingFlags AllMembers =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Assembly Domain = typeof(ScreenCoordinateMapper).Assembly;
    private static readonly Assembly Application = typeof(GestureCoordinator).Assembly;
    private static readonly Assembly Infrastructure = typeof(ParallelVisionPipeline).Assembly;
    private static readonly Assembly Presentation = typeof(HudRenderer).Assembly;

    // The gesture logic must not depend on a library, so that it can be tested everywhere and used with other ones.
    [Fact]
    public void TheDomain_OnlyUsesDotNet()
    {
        Assert.Empty(GetReferences(Domain));
    }

    // The assembly does not show packages and projects that are never used, but .NET lists them for each project.
    [Fact]
    public void TheDomain_HasNoPackagesOrOtherProjects()
    {
        using JsonDocument file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NEXA.Tests.deps.json")));
        IEnumerable<JsonProperty> projects = file.RootElement.GetProperty("targets").EnumerateObject()
            .SelectMany(target => target.Value.EnumerateObject());

        JsonProperty domain = Assert.Single(projects, project => project.Name.StartsWith("NEXA.Domain/", StringComparison.Ordinal));
        JsonProperty application = Assert.Single(projects, project => project.Name.StartsWith("NEXA.Application/", StringComparison.Ordinal));

        Assert.False(domain.Value.TryGetProperty("dependencies", out _));
        Assert.True(application.Value.TryGetProperty("dependencies", out _)); // Makes sure that this name is correct
    }

    [Fact]
    public void TheApplication_DoesNotUseTheOuterLayers()
    {
        Assert.Equal(["NEXA.Domain", "OpenCvSharp", "Serilog"], GetReferences(Application));
    }

    // The main loop passes images on, but it must not process them. Images are released with a method of their base class.
    [Fact]
    public void TheApplication_OnlyUsesTheImageTypeOfOpenCv()
    {
        Assert.Equal(["DisposableObject", "Mat"], GetUsedTypes(Application, "OpenCvSharp"));
    }

    [Fact]
    public void InfrastructureAndPresentation_DoNotUseEachOtherOrTheHost()
    {
        Assert.Equal(["NEXA.Application", "NEXA.Domain"], GetNexaReferences(Infrastructure));
        Assert.Equal(["NEXA.Application", "NEXA.Domain", "NEXA.Plugins"], GetNexaReferences(Presentation)); // The public contract for plugins
    }

    // Only the presentation and the host change settings or the state of a gesture in the domain. Tests may use more.
    [Fact]
    public void InternalMembers_AreOnlyVisibleWhereTheyAreNeeded()
    {
        Assert.Equal(["NEXA", "NEXA.Presentation"], GetFriends(Domain));
        Assert.Empty(GetFriends(Application));
        Assert.Empty(GetFriends(Infrastructure));
        Assert.Empty(GetFriends(Presentation));
    }

    // Window handles only exist on Windows. The domain uses WindowId instead.
    [Fact]
    public void TheDomain_DoesNotUseWindowsHandles()
    {
        IEnumerable<string> handles =
            from type in Domain.GetTypes()
            from member in type.GetMembers(AllMembers)
            where GetTypes(member).SelectMany(GetParts).Any(part => part == typeof(IntPtr) || part == typeof(UIntPtr))
            select $"{type.Name}.{member.Name}";

        Assert.Empty(handles);
    }

    // A handle can also be a part of another type
    [Theory]
    [InlineData(typeof(IntPtr))]
    [InlineData(typeof(IntPtr?))]
    [InlineData(typeof(IntPtr[]))]
    [InlineData(typeof((bool, IntPtr)))]
    [InlineData(typeof(List<Dictionary<int, IntPtr[]>>))]
    public void EveryPartOfAType_IsChecked(Type type)
    {
        Assert.Contains(typeof(IntPtr), GetParts(type));
        Assert.Contains(typeof(IntPtr), GetParts(type.MakeByRefType())); // As in an out parameter
    }

    // OverlayText replaces all characters that OpenCV cannot draw. Some of them would cause an error.
    [Fact]
    public void OnlyOverlayText_DrawsTexts()
    {
        IEnumerable<string?> classes =
            from type in Presentation.GetTypes()
            from method in type.GetMembers(AllMembers).OfType<MethodBase>()
            from called in GetCalledMethods(method)
            where called.DeclaringType == typeof(Cv2) && called.Name is nameof(Cv2.PutText) or nameof(Cv2.GetTextSize)
            select type.FullName;

        Assert.Equal([typeof(OverlayText).FullName], classes.Distinct());
    }

    /// <summary>
    /// Returns all static methods that a method calls.
    /// </summary>
    private static IEnumerable<MethodBase> GetCalledMethods(MethodBase method)
    {
        byte[] code = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        for (int i = 0; i + 4 < code.Length; i++)
        {
            // Other bytes can look like a call, but they hardly ever lead to one of the wanted methods
            if (code[i] == OpCodes.Call.Value && TryFindMethod(method.Module, BitConverter.ToInt32(code, i + 1)) is { } called)
            {
                yield return called;
            }
        }
    }

    private static MethodBase? TryFindMethod(Module module, int token)
    {
        try
        {
            return module.ResolveMethod(token);
        }
        catch (Exception ex) when (ex is ArgumentException or BadImageFormatException)
        {
            return null; // Not a method, or a generic one
        }
    }

    /// <summary>
    /// Returns a type and all types that it consists of, for example the types inside a tuple.
    /// </summary>
    private static IEnumerable<Type> GetParts(Type type)
    {
        IEnumerable<Type> parts = type.HasElementType ? [type.GetElementType()!] : type.GetGenericArguments();
        return parts.SelectMany(GetParts).Append(type);
    }

    private static IEnumerable<Type> GetTypes(MemberInfo member) => member switch
    {
        FieldInfo field => [field.FieldType],
        PropertyInfo property => [property.PropertyType],
        MethodInfo method => method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType),
        ConstructorInfo constructor => constructor.GetParameters().Select(parameter => parameter.ParameterType),
        _ => []
    };

    /// <summary>
    /// Returns the names of all projects of the app that can use the internal members of the assembly.
    /// </summary>
    private static string[] GetFriends(Assembly assembly)
    {
        return assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(attribute => attribute.AssemblyName)
            .Where(name => !name.EndsWith("Tests", StringComparison.Ordinal) && name != "NEXA.Benchmarks")
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static string[] GetNexaReferences(Assembly assembly)
    {
        return GetReferences(assembly).Where(name => name.StartsWith("NEXA", StringComparison.Ordinal)).ToArray();
    }

    /// <summary>
    /// Returns the names of all referenced assemblies that are not part of .NET.
    /// </summary>
    private static string[] GetReferences(Assembly assembly)
    {
        string dotNet = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !File.Exists(Path.Combine(dotNet, name + ".dll")))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Returns the names of all types from a namespace that the assembly uses.
    /// </summary>
    private static string[] GetUsedTypes(Assembly assembly, string usedNamespace)
    {
        using FileStream file = File.OpenRead(assembly.Location);
        using PEReader reader = new(file);
        MetadataReader metadata = reader.GetMetadataReader();

        return metadata.TypeReferences
            .Select(metadata.GetTypeReference)
            .Where(type => metadata.GetString(type.Namespace) == usedNamespace)
            .Select(type => metadata.GetString(type.Name))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}
