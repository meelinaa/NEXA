using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using NEXA.Plugins;
using Serilog;

namespace NEXA.Startup;

/// <summary>
/// Loads the gestures from plugins: every DLL in the folder <c>plugins</c> next to NEXA. Without this folder, no
/// plugin is loaded.
/// <para>
/// <b>Separate:</b> Each DLL is loaded in its own context, so plugins can use different versions of the same library.
/// Only the contract <c>NEXA.Plugins</c> is shared. A DLL that cannot be loaded is skipped.
/// </para>
/// </summary>
public static class PluginLoader
{
    private static readonly ILogger Logger = Log.ForContext(typeof(PluginLoader));

    /// <summary>
    /// Loads all plugins in a folder.
    /// </summary>
    /// <param name="folder">The folder with the DLLs of the plugins.</param>
    /// <returns>One object for each gesture class.</returns>
    public static IReadOnlyList<IGesturePlugin> Load(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        List<IGesturePlugin> plugins = [];
        foreach (string file in Directory.EnumerateFiles(folder, "*.dll").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                // Loaded from a copy in memory, so the file is not locked and can be replaced
                using FileStream stream = File.OpenRead(file);
                Assembly assembly = new PluginContext(file).LoadFromStream(stream);
                foreach (Type type in assembly.GetTypes().Where(IsPlugin))
                {
                    plugins.Add((IGesturePlugin)Activator.CreateInstance(type)!);
                    Logger.Warning("The plugin {Type} from {File} is loaded. It has all the rights of NEXA.", type.FullName, file);
                }
            }
            catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or ReflectionTypeLoadException or TargetInvocationException or MissingMethodException)
            {
                Logger.Error(ex, "The plugin {File} cannot be loaded", file);
            }
        }

        return plugins;
    }

    /// <summary>
    /// Checks whether NEXA can create a plugin from a type: a class that is not abstract and has a constructor without
    /// parameters.
    /// </summary>
    /// <param name="type">The type from the DLL.</param>
    /// <returns><c>true</c> for a plugin.</returns>
    internal static bool IsPlugin(Type type)
    {
        return typeof(IGesturePlugin).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false } &&
               type.GetConstructor(Type.EmptyTypes) != null;
    }

    // Shares the contract with NEXA, and loads everything else from the folder of the plugin
    private sealed class PluginContext(string path) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(path))
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name == typeof(IGesturePlugin).Assembly.GetName().Name)
            {
                return null;
            }

            string? file = _resolver.ResolveAssemblyToPath(assemblyName);
            return file == null ? null : LoadFromAssemblyPath(file);
        }
    }
}
