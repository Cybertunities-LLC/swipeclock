
using System;
using System.IO;
using System.Text;

public sealed class MigrationConsoleLogger : IDisposable
{
    private readonly TextWriter _originalOut;
    private readonly TextWriter _originalError;
    private readonly StreamWriter _logWriter;
    private readonly object _syncRoot = new();

    private bool _disposed;

    public string LogFilePath { get; }

    public MigrationConsoleLogger(string? logDirectory = null)
    {
        _originalOut = Console.Out;
        _originalError = Console.Error;

        // Use a machine-independent default directory.
        logDirectory ??= Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "SwipeclockMigration",
            "Logs");

        Directory.CreateDirectory(logDirectory);

        string fileName =
            $"Swipeclock_{DateTime.UtcNow:yyyyMMdd_HHmmss}_" +
            $"{Guid.NewGuid():N}.txt";

        LogFilePath = Path.GetFullPath(
            Path.Combine(logDirectory, fileName));

        _logWriter = new StreamWriter(
            new FileStream(
                LogFilePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.Read),
            new UTF8Encoding(false))
        {
            AutoFlush = true
        };

        Console.SetOut(
            new TeeTextWriter(
                _originalOut,
                _logWriter,
                _syncRoot,
                "INFO"));

        Console.SetError(
            new TeeTextWriter(
                _originalError,
                _logWriter,
                _syncRoot,
                "ERROR"));

        Console.WriteLine(
            $"Log file: {LogFilePath}");

        Console.WriteLine(
            $"Machine: {Environment.MachineName}");

        Console.WriteLine(
            $"Execution started: {DateTimeOffset.UtcNow:O}");
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
                return;

            Console.WriteLine(
                $"Execution ended: {DateTimeOffset.UtcNow:O}");

            Console.SetOut(_originalOut);
            Console.SetError(_originalError);

            _logWriter.Flush();
            _logWriter.Dispose();

            _disposed = true;
        }
    }

    private sealed class TeeTextWriter : TextWriter
    {
        private readonly TextWriter _consoleWriter;
        private readonly TextWriter _fileWriter;
        private readonly object _syncRoot;
        private readonly string _level;

        private bool _atLineStart = true;

        public override Encoding Encoding =>
            _consoleWriter.Encoding;

        public TeeTextWriter(
            TextWriter consoleWriter,
            TextWriter fileWriter,
            object syncRoot,
            string level)
        {
            _consoleWriter = consoleWriter;
            _fileWriter = fileWriter;
            _syncRoot = syncRoot;
            _level = level;
        }

        private void WriteToFile(string value)
        {
            foreach (char character in value)
            {
                if (_atLineStart)
                {
                    _fileWriter.Write(
                        $"[{DateTimeOffset.UtcNow:O}] " +
                        $"[{_level}] ");

                    _atLineStart = false;
                }

                _fileWriter.Write(character);

                if (character == '\n')
                {
                    _atLineStart = true;
                }
            }
        }

        public override void Write(char value)
        {
            lock (_syncRoot)
            {
                _consoleWriter.Write(value);
                WriteToFile(value.ToString());
            }
        }

        public override void Write(string? value)
        {
            if (value == null)
                return;

            lock (_syncRoot)
            {
                _consoleWriter.Write(value);
                WriteToFile(value);
            }
        }

        public override void WriteLine(string? value)
        {
            lock (_syncRoot)
            {
                _consoleWriter.WriteLine(value);

                WriteToFile(
                    (value ?? string.Empty) + NewLine);
            }
        }

        public override void WriteLine()
        {
            WriteLine(string.Empty);
        }

        public override void Flush()
        {
            lock (_syncRoot)
            {
                _consoleWriter.Flush();
                _fileWriter.Flush();
            }
        }
    }
}
