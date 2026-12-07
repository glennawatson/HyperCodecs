// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Scripts;

/// <summary>Allocations of one type made by one HyperCodecs method.</summary>
/// <param name="Type">The allocated type.</param>
/// <param name="Frame">The innermost HyperCodecs method on the stack.</param>
/// <param name="ObjectsPerOperation">The objects allocated per operation.</param>
/// <param name="BytesPerOperation">The bytes allocated per operation.</param>
/// <param name="IsWhole">Whether the site allocates a whole number of objects every operation.</param>
/// <param name="Explanation">The explanation, or <see langword="null"/> when unexplained.</param>
[DebuggerDisplay("{Type} {BytesPerOperation} B/op in {Frame}")]
internal sealed record AllocationAuditAllocationSite(string Type, string Frame, double ObjectsPerOperation, double BytesPerOperation, bool IsWhole, AllocationAuditExplainedAllocation? Explanation);
