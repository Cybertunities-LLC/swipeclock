
public static class MigrationExecutionLockTest
{
    public static void Run(
        MigrationExecutionLock executionLock)
    {
        ArgumentNullException.ThrowIfNull(executionLock);

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("MIGRATION EXECUTION LOCK TEST");
        Console.WriteLine("========================================");


        // =====================================================
        // VERIFY EXISTING LOCK
        // =====================================================

        executionLock.EnsureHeld();

        Console.WriteLine(
            "Initial lock acquisition: PASSED");


        // =====================================================
        // VERIFY DUPLICATE LOCK ACQUISITION IS BLOCKED
        // =====================================================

        bool duplicateAcquisitionBlocked = false;

        try
        {
            using var duplicateLock =
                MigrationExecutionLock.Acquire();
        }
        catch (InvalidOperationException ex)
            when (ex.InnerException is IOException)
        {
            duplicateAcquisitionBlocked = true;
        }

        if (!duplicateAcquisitionBlocked)
        {
            throw new InvalidOperationException(
                "Duplicate lock acquisition was not blocked.");
        }

        Console.WriteLine(
            "Duplicate lock prevention: PASSED");


        // =====================================================
        // RELEASE ORIGINAL LOCK
        // =====================================================

        executionLock.Dispose();

        if (executionLock.IsHeld)
        {
            throw new InvalidOperationException(
                "Execution lock was not released.");
        }

        Console.WriteLine(
            "Lock release: PASSED");


        // =====================================================
        // VERIFY RELEASED LOCK IS REJECTED
        // =====================================================

        bool releasedLockRejected = false;

        try
        {
            executionLock.EnsureHeld();
        }
        catch (InvalidOperationException)
        {
            releasedLockRejected = true;
        }

        if (!releasedLockRejected)
        {
            throw new InvalidOperationException(
                "Released lock was incorrectly accepted.");
        }

        Console.WriteLine(
            "Released lock validation: PASSED");


        // =====================================================
        // VERIFY LOCK REACQUISITION
        // =====================================================

        using (var reacquiredLock =
               MigrationExecutionLock.Acquire())
        {
            reacquiredLock.EnsureHeld();

            Console.WriteLine(
                "Lock reacquisition: PASSED");
        }


        // =====================================================
        // VERIFY REPEATED DISPOSAL IS SAFE
        // =====================================================

        executionLock.Dispose();

        Console.WriteLine(
            "Repeated disposal: PASSED");


        // =====================================================
        // DISPLAY TEST RESULTS
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("MIGRATION EXECUTION LOCK TEST PASSED");
        Console.WriteLine("========================================");
    }
}
