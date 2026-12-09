// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A run of samples that last the same time, as the decoding time to sample box stores them.</summary>
/// <param name="Count">The samples in the run.</param>
/// <param name="Duration">The ticks each sample lasts.</param>
internal readonly record struct Mp4TestTimeRun(int Count, int Duration);
