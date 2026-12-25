using System.Reflection;

namespace Leigod_Auto_Pause.Installer;

public static class PluginScriptAssets
{
    public const string UpstreamResourceName = "Leigod_Auto_Pause.Plugin.main.js";
    public const string WrapperResourceName = "Leigod_Auto_Pause.Plugin.plugin-wrapper.js";

    public static byte[] LoadUpstreamPluginBytes() => ReadResource(UpstreamResourceName);

    public static byte[] LoadWrapperScriptBytes() => ReadResource(WrapperResourceName);

    private static byte[] ReadResource(string resourceName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded plugin resource was not found: {resourceName}");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var bytes = memory.ToArray();
        if (bytes.Length == 0)
        {
            throw new InvalidDataException($"Embedded plugin resource is empty: {resourceName}");
        }
        return bytes;
    }
}
