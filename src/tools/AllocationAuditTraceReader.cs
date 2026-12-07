// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

namespace HyperCodecs.Scripts;

/// <summary>
/// Follows a trace in order: the benchmark's name, the measured windows its markers delimit (BenchmarkDotNet's
/// engine events, or the allocation harness's), type names, and the allocations sampled inside those windows.
/// </summary>
[DebuggerDisplay("TraceReader: {Name}, {Operations} operations")]
internal sealed class AllocationAuditTraceReader
{
    /// <summary>The namespace prefix of the app code under audit.</summary>
    private const string LibraryPrefix = "HyperCodecs.";

    /// <summary>The benchmark entry point, which configures the measurement process rather than the workload.</summary>
    private const string BenchmarkEntryPointPrefix = "HyperCodecs.Benchmarks.Program.";

    /// <summary>BenchmarkDotNet's engine event source.</summary>
    private const string EngineSource = "BenchmarkDotNet.EngineEventSource";

    /// <summary>The allocation harness's event source (src/benchmarks/HyperCodecs.Benchmarks/AllocationHarness).</summary>
    private const string HarnessSource = "HyperCodecs.AllocationHarness";

    /// <summary>BenchmarkDotNet's event starting a measured iteration.</summary>
    private const string ActualStart = "WorkloadActual/Start";

    /// <summary>BenchmarkDotNet's event ending a measured iteration.</summary>
    private const string ActualStop = "WorkloadActual/Stop";

    /// <summary>The event naming the benchmark; BenchmarkDotNet and the harness use the same name.</summary>
    private const string BenchmarkStart = "Benchmark/Start";

    /// <summary>The harness's event starting a measured window.</summary>
    private const string WindowStart = "Window/Start";

    /// <summary>The harness's event ending a measured window.</summary>
    private const string WindowStop = "Window/Stop";

    /// <summary>The type names by id, shared by every benchmark of a trace.</summary>
    private readonly Dictionary<ulong, string> _typeNames;

    /// <summary>Whether a measured iteration is running.</summary>
    private bool _measuring;

    /// <summary>Initializes a new instance of the <see cref="AllocationAuditTraceReader"/> class.</summary>
    /// <param name="typeNames">The type names by id, which later benchmarks of the same trace keep using.</param>
    internal AllocationAuditTraceReader(Dictionary<ulong, string> typeNames) => _typeNames = typeNames;

    /// <summary>Gets the benchmark's full name, or <see langword="null"/> before it starts.</summary>
    internal string? Name { get; private set; }

    /// <summary>Gets the operations the measured iterations ran.</summary>
    internal long Operations { get; private set; }

    /// <summary>Gets the sampled allocations by type and innermost library method.</summary>
    internal Dictionary<(string Type, string Frame), (long Count, long Bytes)> Sites { get; } = [];

    /// <summary>Gets the sampled allocations by type, with the largest single batch the runtime reported.</summary>
    internal Dictionary<string, (long Count, long Bytes, long LargestBatch)> Types { get; } = [];

    /// <summary>Determines whether an event names the start of a benchmark.</summary>
    /// <param name="data">The event.</param>
    /// <returns><see langword="true"/> for the first event of a benchmark.</returns>
    internal static bool StartsBenchmark(TraceEvent data) =>
        data.ProviderName is EngineSource or HarnessSource && data.EventName == BenchmarkStart;

    /// <summary>Reads one event.</summary>
    /// <param name="data">The event.</param>
    internal void Read(TraceEvent data)
    {
        switch (data)
        {
            case GCBulkTypeTraceData bulk:
            {
                for (var i = 0; i < bulk.Count; i++)
                {
                    var value = bulk.Values(i);
                    _typeNames[value.TypeID] = value.TypeName;
                }

                return;
            }

            case GCSampledObjectAllocationTraceData sample when _measuring:
            {
                Record(_typeNames.GetValueOrDefault(sample.TypeID, $"type 0x{sample.TypeID:X}"), sample.CallStack(), sample.ObjectCountForTypeSample, sample.TotalSizeForTypeSample);
                return;
            }
        }

        if (data.ProviderName is EngineSource or HarnessSource)
        {
            ReadEngine(data);
        }
    }

    /// <summary>Gets the innermost library frame, including code inlined into the benchmark method.</summary>
    /// <param name="stack">The call stack, innermost first.</param>
    /// <returns>The method, or null when only the harness and runtime are on the stack.</returns>
    private static TraceCodeAddress? LibraryFrame(TraceCallStack? stack)
    {
        for (var frame = stack; frame is not null; frame = frame.Caller)
        {
            var name = frame.CodeAddress.FullMethodName ?? string.Empty;
            if (name.StartsWith(BenchmarkEntryPointPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (name.StartsWith(LibraryPrefix, StringComparison.Ordinal))
            {
                return frame.CodeAddress;
            }
        }

        return null;
    }

    /// <summary>Follows the iteration or window events.</summary>
    /// <param name="data">The engine or harness event.</param>
    private void ReadEngine(TraceEvent data)
    {
        switch (data.EventName)
        {
            case BenchmarkStart:
            {
                Name = data.PayloadByName("benchmarkName") as string;
                break;
            }

            case ActualStart:
            {
                _measuring = true;
                Operations += Convert.ToInt64(data.PayloadByName("totalOperations"), CultureInfo.InvariantCulture);
                break;
            }

            case WindowStart:
            {
                _measuring = true;
                break;
            }

            case ActualStop:
            {
                _measuring = false;
                break;
            }

            case WindowStop:
            {
                _measuring = false;
                Operations += Convert.ToInt64(data.PayloadByName("totalOperations"), CultureInfo.InvariantCulture);
                break;
            }
        }
    }

    /// <summary>Adds a sample made by library code.</summary>
    /// <param name="type">The allocated type.</param>
    /// <param name="stack">The call stack.</param>
    /// <param name="count">The objects the sample stands for.</param>
    /// <param name="bytes">The bytes the sample stands for.</param>
    private void Record(string type, TraceCallStack? stack, long count, long bytes)
    {
        if (LibraryFrame(stack) is not { } address)
        {
            return;
        }

        var frame = address.FullMethodName ?? string.Empty;
        var current = Sites.GetValueOrDefault((type, frame));
        Sites[(type, frame)] = (current.Count + count, current.Bytes + bytes);
        var total = Types.GetValueOrDefault(type);
        Types[type] = (total.Count + count, total.Bytes + bytes, Math.Max(total.LargestBatch, bytes));
    }
}
