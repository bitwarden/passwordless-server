namespace PasswordlessExport;

internal sealed class UsageException(string message) : Exception(message);

internal sealed record Options
{
    public const string DefaultApiUrl = "https://v4.passwordless.dev";
    public const int DefaultConcurrency = 4;
    public const int MaxConcurrency = 16;

    public Uri ApiUrl { get; init; } = new(DefaultApiUrl);
    public string? OutputPath { get; init; }
    public string? UserIdsFile { get; init; }
    public string? SecretFile { get; init; }
    public int Concurrency { get; init; } = DefaultConcurrency;
    public bool Force { get; init; }
    public bool AllowPartial { get; init; }
    public bool ShowHelp { get; init; }
    public bool ShowVersion { get; init; }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string? inlineValue = null;
            var eq = arg.IndexOf('=');
            if (arg.StartsWith("--", StringComparison.Ordinal) && eq > 0)
            {
                inlineValue = arg[(eq + 1)..];
                arg = arg[..eq];
            }

            string Value()
            {
                if (inlineValue is not null) return inlineValue;
                if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                    throw new UsageException($"Option '{arg}' requires a value.");
                return args[++i];
            }

            switch (arg)
            {
                case "-h" or "--help":
                    o = o with { ShowHelp = true };
                    break;
                case "--version":
                    o = o with { ShowVersion = true };
                    break;
                case "-o" or "--output":
                    o = o with { OutputPath = Value() };
                    break;
                case "--api-url":
                    o = o with { ApiUrl = ParseApiUrl(Value()) };
                    break;
                case "--user-ids":
                    o = o with { UserIdsFile = Value() };
                    break;
                case "--secret-file":
                    o = o with { SecretFile = Value() };
                    break;
                case "--concurrency":
                    var raw = Value();
                    if (!int.TryParse(raw, out var n) || n < 1 || n > MaxConcurrency)
                        throw new UsageException($"--concurrency must be a whole number between 1 and {MaxConcurrency}.");
                    o = o with { Concurrency = n };
                    break;
                case "--force":
                    o = o with { Force = true };
                    break;
                case "--allow-partial":
                    o = o with { AllowPartial = true };
                    break;
                case "--secret" or "--api-secret" or "--key":
                    throw new UsageException(
                        "For security, the API secret cannot be passed as a command-line argument " +
                        "(it would be visible in shell history and process listings). " +
                        "Use the interactive prompt, the PASSWORDLESS_API_SECRET environment variable, or --secret-file.");
                default:
                    throw new UsageException($"Unknown option '{args[i]}'. Run with --help to see available options.");
            }
        }
        return o;
    }

    private static Uri ParseApiUrl(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
            throw new UsageException($"--api-url '{value}' is not a valid absolute URL.");

        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new UsageException("--api-url must not contain credentials, a query string or a fragment.");

        var isHttps = uri.Scheme == Uri.UriSchemeHttps;
        var isLoopbackHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
        if (!isHttps && !isLoopbackHttp)
            throw new UsageException(
                "--api-url must use https:// (plain http:// is only allowed for localhost, e.g. a local self-hosted instance).");

        // Normalise to a trailing slash so relative paths resolve under any base path.
        var s = uri.GetLeftPart(UriPartial.Path);
        return new Uri(s.EndsWith('/') ? s : s + "/");
    }

    public const string HelpText = """
        passwordless-export — export your application's data from passwordless.dev

        USAGE
          passwordless-export [options]

        The API secret is read, in order of preference, from:
          1. --secret-file <path>
          2. the PASSWORDLESS_API_SECRET environment variable
          3. standard input, if it is piped
          4. an interactive prompt (input is hidden)

        OPTIONS
          -o, --output <path>      Where to write the export.
                                   Default: passwordless-export-<appId>-<UTC timestamp>.json
              --user-ids <path>    Text file of user IDs (one per line) to export in addition
                                   to those the API lists. Needed for apps with 1,000+ users.
              --api-url <url>      API base URL. Default: https://v4.passwordless.dev
              --secret-file <path> Read the API secret from the first line of this file.
              --concurrency <n>    Parallel requests, 1-16. Default: 4
              --allow-partial      Write the export even if it may be missing users.
              --force              Overwrite the output file if it already exists.
              --version            Print the version and exit.
          -h, --help               Print this help and exit.

        EXIT CODES
          0 success · 1 error · 2 invalid usage · 3 authentication failed
          4 export would be incomplete (see --user-ids) · 130 cancelled
        """;
}
