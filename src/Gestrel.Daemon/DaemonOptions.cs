namespace Gestrel.Daemon;

internal sealed record DaemonOptions
{
    /// <summary>Separate config directory and single-instance name; coexists with an installed copy.</summary>
    public bool Dev { get; init; }

    /// <summary>Log decisions only; never swallow, inject or execute.</summary>
    public bool NoSwallow { get; init; }

    public bool Verbose { get; init; }

    public bool AutoStart { get; init; }

    /// <summary>Integration tests: treat input injected by other programs as physical.</summary>
    public bool TestAcceptInjected { get; init; }

    public string? ConfigDir { get; init; }

    public static DaemonOptions Parse(string[] args)
    {
        var o = new DaemonOptions();
        for (var i = 0; i < args.Length; i++)
        {
            o = args[i] switch
            {
                "--dev" => o with { Dev = true },
                "--no-swallow" => o with { NoSwallow = true },
                "--verbose" => o with { Verbose = true },
                "--autostart" => o with { AutoStart = true },
                "--test-accept-injected" => o with { TestAcceptInjected = true },
                "--config-dir" when i + 1 < args.Length => o with { ConfigDir = args[++i] },
                _ => o,
            };
        }

        return o;
    }

    public string InstanceName => Dev ? "Gestrel.Daemon.Dev" : "Gestrel.Daemon";
}
