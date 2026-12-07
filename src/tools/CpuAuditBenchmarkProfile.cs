// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Scripts;

/// <summary>What one benchmark spends per measured operation.</summary>
/// <param name="Name">The benchmark's full name.</param>
/// <param name="Operations">The operations the measured iterations ran.</param>
/// <param name="Samples">The CPU samples taken in them.</param>
/// <param name="MicrosecondsPerOperation">The measured time per operation.</param>
/// <param name="Methods">Each method's share of the samples with its callees, busiest first.</param>
/// <param name="Self">Each method's share of the samples in its own code, busiest first.</param>
[DebuggerDisplay("{Name}: {MicrosecondsPerOperation} us/op")]
internal sealed record CpuAuditBenchmarkProfile(string Name, long Operations, long Samples, double MicrosecondsPerOperation, List<CpuAuditMethodTime> Methods, List<CpuAuditMethodTime> Self);
