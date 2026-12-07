// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Scripts;

/// <summary>The time a method and its callees take per operation.</summary>
/// <param name="Name">The method.</param>
/// <param name="Share">Its share of the samples, in percent.</param>
/// <param name="MicrosecondsPerOperation">Its time per operation.</param>
[DebuggerDisplay("{Name}: {Share}%")]
internal sealed record CpuAuditMethodTime(string Name, double Share, double MicrosecondsPerOperation);
