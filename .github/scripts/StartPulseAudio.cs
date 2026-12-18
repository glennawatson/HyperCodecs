// Starts a PulseAudio server with a null output on Linux, so the audio output tests have a server to talk to. It does nothing elsewhere.
using System.Diagnostics;

if (!OperatingSystem.IsLinux())
{
    return 0;
}

using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));

return await RunAsync("pulseaudio", ["--start", "--exit-idle-time=-1"], timeout.Token) is 0
    && await RunAsync("pactl", ["load-module", "module-null-sink", "sink_name=ci_output"], timeout.Token) is 0
        ? 0
        : 1;

static async Task<int> RunAsync(string program, string[] arguments, CancellationToken cancellationToken)
{
    var start = new ProcessStartInfo(program);
    foreach (var argument in arguments)
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start);
    if (process is null)
    {
        Console.WriteLine($"::error::{program} did not start.");
        return 1;
    }

    await process.WaitForExitAsync(cancellationToken);
    if (process.ExitCode != 0)
    {
        Console.WriteLine($"::error::{program} exited with {process.ExitCode}.");
    }

    return process.ExitCode;
}
