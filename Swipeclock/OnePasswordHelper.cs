using System.Diagnostics;

public static class OnePasswordHelper
{
    public static async Task<string> GetDocumentAsync(
        string itemName,
        string vaultName = "Private")
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "op",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("document");
        startInfo.ArgumentList.Add("get");
        startInfo.ArgumentList.Add(itemName);
        startInfo.ArgumentList.Add("--vault");
        startInfo.ArgumentList.Add(vaultName);

        using var process = new Process
        {
            StartInfo = startInfo
        };

        process.Start();

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        string output = await outputTask;
        string error = await errorTask;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"1Password CLI failed: {error}");
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            throw new InvalidOperationException(
                "1Password returned an empty document.");
        }

        return output;
    }
}