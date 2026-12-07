// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Scripts;

/// <summary>An allocation that is expected, with the reason it is acceptable.</summary>
/// <param name="Type">The allocated type name, or a prefix of it.</param>
/// <param name="Frame">The HyperCodecs method that allocates, or a prefix of it.</param>
/// <param name="Reason">Why the allocation is acceptable.</param>
[DebuggerDisplay("{Type} in {Frame}")]
internal sealed record AllocationAuditExplainedAllocation(string Type, string Frame, string Reason);
