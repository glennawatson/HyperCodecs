// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers;

/// <summary>The contiguous consumed prefix and any rows selected ahead of it.</summary>
/// <param name="Next">The first unread row.</param>
/// <param name="Taken">Rows consumed ahead of the prefix, allocated only for out-of-order tables.</param>
internal readonly record struct WaveExtendedSizesTableCursor(uint Next, HashSet<uint>? Taken);
