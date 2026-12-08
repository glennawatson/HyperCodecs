// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>An index specifier of a test index object: a stream and what kind of packet its entries name.</summary>
/// <param name="Stream">The stream number.</param>
/// <param name="IndexType">The index type: 1 nearest data packet, 2 nearest object, 3 nearest clean point.</param>
internal readonly record struct AsfTestIndexSpecifier(int Stream, int IndexType);
