// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>Provides filtered scanline blocks in PNG datastream order.</summary>
internal interface IPngFilteredRows
{
    /// <summary>Gets a value indicating whether there is another block.</summary>
    internal bool HasMore { get; }

    /// <summary>Writes the next nonempty block.</summary>
    /// <param name="block">The scratch buffer including space for a filter code.</param>
    /// <param name="cancellationToken">Cancels filtering.</param>
    /// <returns>The number of bytes written.</returns>
    internal int ReadNext(scoped Span<byte> block, CancellationToken cancellationToken);
}
