// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Scripts;

/// <summary>Runs the same workload in a checkout and records its evidence directory.</summary>
/// <param name="Root">The checkout.</param>
/// <param name="Name">The evidence directory name.</param>
/// <param name="Arguments">The measurement settings.</param>
internal sealed record CompareBenchmarksComparisonRun(string Root, string Name, string[] Arguments);
