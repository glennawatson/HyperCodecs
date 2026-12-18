// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The writable range of a block and the available history of its frame.</summary>
/// <param name="Start">The first output byte of this block.</param>
/// <param name="End">The maximum exclusive output offset of the block.</param>
/// <param name="Window">The largest allowed distance to a previously written byte.</param>
internal readonly record struct ZstandardOutputBounds(int Start, int End, ulong Window);
