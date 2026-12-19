using System.Reflection;

namespace PasswordlessExport;

internal static class Program
{
    public static string Version { get; } =
        typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    private static async Task<int> Main(string[] args)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true; // let us clean up the partial file
            cts.Cancel();
        };

        try
        {
            var options = Options.Parse(args);
            if (options.ShowHelp)
            {
                Console.WriteLine(Options.HelpText);
                return 0;
            }
            if (options.ShowVersion)
            {
                Console.WriteLine(Version);
                return 0;
            }

            Console.Error.WriteLine($"passwordless-export {Version}");
            var secret = ApiSecret.Read(options);
            Console.Error.WriteLine($"Application: {secret.AppId}   API: {options.ApiUrl}");

            var outputPath = options.OutputPath
                             ?? $"passwordless-export-{secret.AppId}-{DateTime.UtcNow:yyyyMMdd'T'HHmmss'Z'}.json";

            await using var file = new SecureFile(outputPath, options.Force);
            using var api = new ApiClient(options.ApiUrl, secret, options.Concurrency);

            var summary = await new Exporter(api, secret, options).RunAsync(file, cts.Token);
            await file.CommitAsync();
            var sha256 = await SecureFile.Sha256Async(file.FinalPath);

            Console.Error.WriteLine();
            Console.Error.WriteLine(summary.Complete ? "Export complete." : "Export finished, but it is INCOMPLETE.");
            Console.Error.WriteLine($"  Users:        {summary.Users:N0}");
            Console.Error.WriteLine($"  Passkeys:     {summary.Credentials:N0}");
            Console.Error.WriteLine($"  Aliases:      {summary.Aliases:N0} ({summary.AliasesWithPlaintext:N0} with readable values)");
            Console.Error.WriteLine($"  File:         {file.FinalPath}");
            Console.Error.WriteLine($"  SHA-256:      {sha256}");
            foreach (var w in summary.Warnings)
                Console.Error.WriteLine($"  Warning: {w}");
            Console.Error.WriteLine();
            Console.Error.WriteLine(
                "This file contains user identifiers and may contain email addresses. Store it somewhere " +
                "access-controlled, and delete it once your migration is finished.");
            return 0;
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 2;
        }
        catch (AuthenticationFailedException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 3;
        }
        catch (IncompleteExportException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            Console.Error.WriteLine("Nothing was written.");
            return 4;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            Console.Error.WriteLine("Cancelled. Nothing was written.");
            return 130;
        }
        catch (ApiException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            Console.Error.WriteLine("Nothing was written. It is safe to run the tool again.");
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Error writing the export file: {ex.Message}");
            return 1;
        }
    }
}
