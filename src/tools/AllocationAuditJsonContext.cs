// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace HyperCodecs.Scripts;

/// <summary>Source generated JSON for the explained allocations file.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(List<AllocationAuditExplainedAllocation>))]
internal sealed partial class AllocationAuditJsonContext : JsonSerializerContext;
