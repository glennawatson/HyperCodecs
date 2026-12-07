// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Scripts;

/// <summary>What one benchmark allocates of one type per operation.</summary>
/// <param name="Type">The allocated type.</param>
/// <param name="ObjectsPerOperation">The objects per operation; a whole count when <paramref name="IsWhole"/>.</param>
/// <param name="BytesPerOperation">The bytes per operation.</param>
/// <param name="ResolutionPerOperation">
/// The bytes per operation one batch of samples stands for: a batch reported across the start or end of the
/// measurement moves the total by at most this much, so differences within it are not measurable.
/// </param>
/// <param name="IsWhole">Whether the type is allocated a whole number of times every operation.</param>
[DebuggerDisplay("{Type}: {BytesPerOperation} B/op")]
internal sealed record AllocationAuditTypeAllocations(string Type, double ObjectsPerOperation, double BytesPerOperation, double ResolutionPerOperation, bool IsWhole);
