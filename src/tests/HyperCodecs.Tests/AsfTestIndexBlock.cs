// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>One block of a test index object.</summary>
/// <param name="Positions">The block position of each specifier's column.</param>
/// <param name="Entries">The offsets of the entries, each entry's offset for every specifier in turn.</param>
/// <param name="DeclaredCount">The entry count the block states, or -1 to state the number of entries given.</param>
internal sealed record AsfTestIndexBlock(long[] Positions, uint[] Entries, int DeclaredCount);
