using System.Text;
using System.Text.RegularExpressions;

namespace PasswordlessExport;

/// <summary>
/// The application's API secret. ToString() is masked so the value can't leak into logs by accident.
/// </summary>
internal sealed partial class ApiSecret
{
    public const string EnvironmentVariable = "PASSWORDLESS_API_SECRET";

    // Format issued by passwordless.dev: "<appId>:secret:<32 hex chars>". Self-hosted dev keys can be
    // shorter, so only the shape is enforced here; the server is the real authority.
    [GeneratedRegex("^(?<app>[A-Za-z0-9_-]{1,128}):secret:[A-Za-z0-9]{1,256}$")]
    private static partial Regex SecretFormat();

    public string Value { get; }
    public string AppId { get; }

    private ApiSecret(string value, string appId)
    {
        Value = value;
        AppId = appId;
    }

    public override string ToString() => $"{AppId}:secret:********";

    public static ApiSecret Parse(string raw)
    {
        var value = raw.Trim();
        if (value.Length == 0)
            throw new UsageException("No API secret was provided.");

        if (value.Contains(":public:", StringComparison.Ordinal))
            throw new UsageException(
                "That is your application's PUBLIC key. This tool needs the API SECRET " +
                "(it looks like 'myapp:secret:…'). You can find it in the admin console under your application's settings.");

        var match = SecretFormat().Match(value);
        if (!match.Success)
            throw new UsageException(
                "The API secret doesn't look right. It should look like 'myapp:secret:' followed by letters and numbers.");

        return new ApiSecret(value, match.Groups["app"].Value);
    }

    public static ApiSecret Read(Options options)
    {
        if (options.SecretFile is { } path)
        {
            if (!File.Exists(path))
                throw new UsageException($"Secret file '{path}' does not exist.");
            WarnIfFileIsShared(path);
            using var reader = new StreamReader(path, Encoding.UTF8);
            return Parse(reader.ReadLine() ?? string.Empty);
        }

        var env = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env))
        {
            Console.Error.WriteLine($"Using API secret from the {EnvironmentVariable} environment variable.");
            return Parse(env);
        }

        if (Console.IsInputRedirected)
            return Parse(Console.In.ReadLine() ?? string.Empty);

        return Parse(PromptHidden("Paste your API secret (input is hidden) and press Enter: "));
    }

    private static string PromptHidden(string prompt)
    {
        Console.Error.Write(prompt);
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
                break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (sb.Length > 0) sb.Length--;
                continue;
            }
            if (!char.IsControl(key.KeyChar))
                sb.Append(key.KeyChar);
        }
        Console.Error.WriteLine();
        return sb.ToString();
    }

    private static void WarnIfFileIsShared(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        var mode = File.GetUnixFileMode(path);
        const UnixFileMode groupOrOther =
            UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((mode & groupOrOther) != 0)
            Console.Error.WriteLine(
                $"Warning: '{path}' can be read by other users on this machine. Consider running: chmod 600 \"{path}\"");
    }
}
