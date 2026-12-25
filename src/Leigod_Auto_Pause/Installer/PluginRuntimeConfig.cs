using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Leigod_Auto_Pause.Installer;

public sealed class PluginRuntimeConfig
{
    public const string FolderName = "LeigodPatcher";
    public const string FileName = "plugin-config.json";

    public const int MinTimeoutMs = 1000;
    public const int MaxTimeoutMs = 86_400_000;
    public const int DefaultTemplateGraceTimeoutMs = 60_000;

    public const string DefaultComment =
        "可选配置（单位毫秒）。graceTimeoutMs：游戏退出/未运行后的自动暂停超时，60000=1分钟、600000=10分钟；设为 null 则跟随界面设置/默认。startupWaitTimeoutMs：开启加速后游戏一直未启动的超时，null 表示不修改。修改保存后重启雷神生效。";

    [JsonPropertyName("graceTimeoutMs")]
    public int? GraceTimeoutMs { get; set; }

    [JsonPropertyName("startupWaitTimeoutMs")]
    public int? StartupWaitTimeoutMs { get; set; }

    [JsonPropertyName("_comment")]
    public string? Comment { get; set; }

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static string GetDefaultConfigPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            FolderName,
            FileName);
    }

    public static int? SanitizeTimeoutMs(int? value)
    {
        if (value is null)
        {
            return null;
        }
        if (value < MinTimeoutMs || value > MaxTimeoutMs)
        {
            return null;
        }
        return value;
    }

    public static PluginRuntimeConfig Normalize(PluginRuntimeConfig? config)
    {
        if (config is null)
        {
            return new PluginRuntimeConfig();
        }
        return new PluginRuntimeConfig
        {
            GraceTimeoutMs = SanitizeTimeoutMs(config.GraceTimeoutMs),
            StartupWaitTimeoutMs = SanitizeTimeoutMs(config.StartupWaitTimeoutMs)
        };
    }

    public static void EnsureTemplate(string configFilePath)
    {
        if (File.Exists(configFilePath))
        {
            return;
        }

        var directory = Path.GetDirectoryName(configFilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var template = new PluginRuntimeConfig
        {
            GraceTimeoutMs = DefaultTemplateGraceTimeoutMs,
            StartupWaitTimeoutMs = null,
            Comment = DefaultComment
        };
        var json = JsonSerializer.Serialize(template, SerializerOptions) + "\n";
        File.WriteAllText(configFilePath, json, new UTF8Encoding(false));
    }

    public static PluginRuntimeConfig LoadNormalized(string configFilePath)
    {
        try
        {
            if (!File.Exists(configFilePath))
            {
                return new PluginRuntimeConfig();
            }
            var json = File.ReadAllText(configFilePath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<PluginRuntimeConfig>(json, SerializerOptions);
            return Normalize(parsed);
        }
        catch
        {
            // Corrupt config falls back to not overriding UI/default values.
            return new PluginRuntimeConfig();
        }
    }
}
