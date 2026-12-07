// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers;

/// <summary>The RF64 size fields and stream offsets needed during the chunk scan.</summary>
/// <param name="End">The bounded end of the form.</param>
/// <param name="Data">The size of the data chunk when it uses the 32-bit sentinel.</param>
/// <param name="TableStart">The first overflow row.</param>
/// <param name="TableCount">The number of rows.</param>
internal readonly record struct WaveRf64Sizes(long End, long Data, long TableStart, uint TableCount);
