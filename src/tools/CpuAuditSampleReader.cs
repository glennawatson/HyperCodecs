// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;

namespace HyperCodecs.Scripts;

/// <summary>
/// Follows a trace in order: the benchmark's name, the measured iterations BenchmarkDotNet marks with its engine
/// events, and the CPU samples of the thread running the workload inside them.
/// </summary>
/// <param name="name">The benchmark's full name.</param>
[DebuggerDisplay("SampleReader: {Name}, {Samples} samples")]
internal sealed class CpuAuditSampleReader(string name)
{
    /// <summary>The engine's event source.</summary>
    internal const string EngineSource = "BenchmarkDotNet.EngineEventSource";

    /// <summary>The sample profiler's provider.</summary>
    private const string SampleProvider = "Microsoft-DotNETCore-SampleProfiler";

    /// <summary>The frame BenchmarkDotNet runs the measured workload in.</summary>
    private const string WorkloadMarker = "WorkloadAction";

    /// <summary>The dispatch frame for BenchmarkDotNet's in-process ValueTask workloads.</summary>
    private const string AsyncWorkloadMarker = "WorkloadValueTaskSource.Continue(";

    /// <summary>The frames of the current sample inside the workload, innermost first.</summary>
    private readonly List<string> _frames = [];

    /// <summary>The frames already counted for the current sample, so recursion counts once.</summary>
    private readonly HashSet<string> _seen = [];

    /// <summary>When the current measured iteration started, or -1 outside one.</summary>
    private double _started = -1;

    /// <summary>Gets the benchmark's full name.</summary>
    internal string Name { get; } = name;

    /// <summary>Gets the operations the measured iterations ran.</summary>
    internal long Operations { get; private set; }

    /// <summary>Gets the time the measured iterations took, in nanoseconds.</summary>
    internal double Nanoseconds { get; private set; }

    /// <summary>Gets the workload samples taken in measured iterations.</summary>
    internal long Samples { get; private set; }

    /// <summary>Gets the samples each method was on the stack for.</summary>
    internal Dictionary<string, long> Inclusive { get; } = [];

    /// <summary>Gets the samples each method was the sampled frame for.</summary>
    internal Dictionary<string, long> Self { get; } = [];

    /// <summary>Reads one event.</summary>
    /// <param name="data">The event.</param>
    internal void Read(TraceEvent data)
    {
        if (data.ProviderName == EngineSource)
        {
            ReadEngine(data);
            return;
        }

        if (_started >= 0 && data.ProviderName == SampleProvider)
        {
            Record(data.CallStack());
        }
    }

    /// <summary>Follows the engine's iteration events.</summary>
    /// <param name="data">The engine event.</param>
    private void ReadEngine(TraceEvent data)
    {
        switch (data.EventName)
        {
            case "WorkloadActual/Start":
            {
                _started = data.TimeStampRelativeMSec;
                Operations += Convert.ToInt64(data.PayloadByName("totalOperations"), CultureInfo.InvariantCulture);
                break;
            }

            case "WorkloadActual/Stop" when _started >= 0:
            {
                Nanoseconds += (data.TimeStampRelativeMSec - _started) * CpuAudit.NanosecondsPerMicrosecond * CpuAudit.NanosecondsPerMicrosecond;
                _started = -1;
                break;
            }
        }
    }

    /// <summary>
    /// Counts a sample of the workload thread: once for each method between the sampled frame and the workload
    /// loop, so the harness above it and recursion are left out, and once as self time for the sampled frame.
    /// </summary>
    /// <param name="stack">The call stack, innermost first.</param>
    private void Record(TraceCallStack? stack)
    {
        _frames.Clear();
        var inWorkload = false;
        for (var frame = stack; frame is not null; frame = frame.Caller)
        {
            var name = frame.CodeAddress.FullMethodName is { Length: > 0 } method ? method : $"{frame.CodeAddress.ModuleName}!?";
            if (name.Contains(WorkloadMarker, StringComparison.Ordinal) || name.Contains(AsyncWorkloadMarker, StringComparison.Ordinal))
            {
                inWorkload = true;
                break;
            }

            _frames.Add(name);
        }

        if (!inWorkload)
        {
            return;
        }

        Samples++;

        if (_frames.Count > 0)
        {
            Self[_frames[0]] = Self.GetValueOrDefault(_frames[0]) + 1;
        }

        _seen.Clear();
        foreach (var name in _frames)
        {
            if (_seen.Add(name))
            {
                Inclusive[name] = Inclusive.GetValueOrDefault(name) + 1;
            }
        }
    }
}
