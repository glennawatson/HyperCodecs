// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig2;

/// <summary>The dictionary mode and adaptive coordinates that must match before contexts can be restored.</summary>
/// <param name="Templates">The coding mode and template flag bits.</param>
/// <param name="GenericOffsets">The original generic adaptive coordinates in byte order.</param>
/// <param name="Refinement">The refinement template and its adaptive coordinates.</param>
/// <param name="ContextCount">The number of active bitmap contexts.</param>
internal readonly record struct DictionaryContextLayout(ushort Templates, ulong GenericOffsets, RefinementSettings? Refinement, int ContextCount)
{
    /// <summary>Gets the compatibility signature for saving or restoring bitmap statistics.</summary>
    /// <param name="data">The complete dictionary payload.</param>
    /// <param name="header">The validated dictionary header.</param>
    /// <returns>The signature and number of active context states.</returns>
    internal static DictionaryContextLayout Read(ReadOnlySpan<byte> data, in DictionaryHeader header)
    {
        var adaptive = data.Slice(sizeof(ushort), header.GenericOffsetsLength);
        var generic = adaptive.Length switch
        {
            sizeof(ulong) => BinaryPrimitives.ReadUInt64BigEndian(adaptive),
            sizeof(ushort) => BinaryPrimitives.ReadUInt16BigEndian(adaptive),
            _ => 0UL,
        };

        // The other bitmap procedure is never used and its contexts stay at zero in a matching dictionary.
        var count = header.Refinement is { } refinement
            ? RefinementBitmaps.GetContextCount(refinement)
            : GenericTemplate.GetContextCount(header.GenericTemplate);
        return new(header.ContextTemplates, generic, header.Refinement, count);
    }
}
