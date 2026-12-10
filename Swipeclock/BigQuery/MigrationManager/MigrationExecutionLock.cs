
public sealed class MigrationExecutionLock : IDisposable
{
    private FileStream? _lockStream;

    private MigrationExecutionLock(FileStream lockStream)
    {
        _lockStream = lockStream;
    }


    // =========================================================
    // ACQUIRE EXCLUSIVE LOCAL EXECUTION LOCK
    // =========================================================

    public static MigrationExecutionLock Acquire()
    {
        string lockDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "SwipeclockMigration");

        Directory.CreateDirectory(lockDirectory);

        string lockPath = Path.Combine(
            lockDirectory,
            "migration-execution.lock");

        FileStream lockStream;

        try
        {
            lockStream = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                "Unable to acquire the migration execution lock. " +
                "Another local migration process may be running.",
                ex);
        }

        Console.WriteLine(
            "Exclusive local migration execution lock acquired.");

        return new MigrationExecutionLock(lockStream);
    }


    // =========================================================
    // CHECK LOCK STATE
    // =========================================================

    public bool IsHeld =>
        _lockStream != null;

    public void EnsureHeld()
    {
        if (!IsHeld)
        {
            throw new InvalidOperationException(
                "The migration execution lock is not held.");
        }
    }


    // =========================================================
    // RELEASE EXECUTION LOCK
    // =========================================================

    public void Dispose()
    {
        var stream = Interlocked.Exchange(
            ref _lockStream,
            null);

        if (stream == null)
        {
            return;
        }

        stream.Dispose();

        Console.WriteLine(
            "Local migration execution lock released.");
    }
}
