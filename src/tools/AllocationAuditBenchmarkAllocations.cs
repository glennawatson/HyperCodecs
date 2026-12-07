// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Scripts;

/// <summary>What one benchmark allocates per measured operation.</summary>
/// <param name="Name">The benchmark's full name.</param>
/// <param name="Operations">The operations the measured iterations ran.</param>
/// <param name="BytesPerOperation">The library bytes per operation.</param>
/// <param name="Sites">The allocation sites, largest first; batched samples make the split between sites indicative.</param>
/// <param name="Types">The allocations by type, largest first.</param>
[DebuggerDisplay("{Name}: {BytesPerOperation} B/op")]
internal sealed record AllocationAuditBenchmarkAllocations(
    string Name,
    long Operations,
    double BytesPerOperation,
    List<AllocationAuditAllocationSite> Sites,
    List<AllocationAuditTypeAllocations> Types);
