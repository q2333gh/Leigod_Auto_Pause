using System.Text;

namespace Leigod_Auto_Pause;

public static class PatchLog
{
    private static readonly object SyncRoot = new();
    private static readonly List<StreamWriter> Writers = [];
    private static TextWriter? _originalOut;
    private static TextWriter? _originalError;
    private static bool _initialized;

    public static string AppDataLogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "LeigodPatcher",
        "launcher.log");

    public static string? InstallDirectoryLogPath { get; private set; }

    public static void Initialize()
    {
        lock (SyncRoot)
        {
            if (_initialized)
            {
                AttachConsoleWriters();
                return;
            }

            _originalOut = Console.Out;
            _originalError = Console.Error;
            Directory.CreateDirectory(Path.GetDirectoryName(AppDataLogPath)!);
            Writers.Add(CreateWriter(AppDataLogPath));

            var installLogPath = Path.Combine(AppContext.BaseDirectory, "Leigod_Auto_Pause.log");
            try
            {
                Writers.Add(CreateWriter(installLogPath));
                InstallDirectoryLogPath = installLogPath;
            }
            catch
            {
                InstallDirectoryLogPath = null;
            }

            _initialized = true;
            AttachConsoleWriters();
        }

        Write($"===== session start {DateTime.Now:yyyy-MM-dd HH:mm:ss} =====");
        Write($"exe={Environment.ProcessPath}");
        Write($"baseDir={AppContext.BaseDirectory}");
        Write($"appDataLog={AppDataLogPath}");
        if (!string.IsNullOrWhiteSpace(InstallDirectoryLogPath))
        {
            Write($"installLog={InstallDirectoryLogPath}");
        }
    }

    public static void AttachConsole()
    {
        lock (SyncRoot)
        {
            AttachConsoleWriters();
        }
    }

    public static void Write(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss.fff}] {message}";
        lock (SyncRoot)
        {
            foreach (var writer in Writers)
            {
                writer.WriteLine(line);
                writer.Flush();
            }
        }
    }

    private static StreamWriter CreateWriter(string path)
    {
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };
    }

    private static void AttachConsoleWriters()
    {
        var tee = new TeeTextWriter(_originalOut ?? TextWriter.Null, Write);
        Console.SetOut(tee);
        Console.SetError(tee);
    }

    private sealed class TeeTextWriter : TextWriter
    {
        private readonly TextWriter _console;
        private readonly Action<string> _writeLine;

        public TeeTextWriter(TextWriter console, Action<string> writeLine)
        {
            _console = console;
            _writeLine = writeLine;
        }

        public override Encoding Encoding => Encoding.UTF8;

        public override void WriteLine(string? value)
        {
            _writeLine(value ?? string.Empty);
            try
            {
                _console.WriteLine(value);
            }
            catch
            {
                // WinExe may not have a console yet.
            }
        }

        public override void Write(char value)
        {
            try
            {
                _console.Write(value);
            }
            catch
            {
            }
        }
    }
}
