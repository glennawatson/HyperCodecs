// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Consumes the symbols of a sequential or progressive Huffman scan.</summary>
internal interface IJpegHuffmanSink : IJpegRestartSink
{
    /// <summary>Gets whether correction bits need packing, rather than only counting Huffman symbols.</summary>
    static abstract bool ConsumesRawBits { get; }

    /// <summary>Consumes one DC difference.</summary>
    /// <param name="pair">The DC table index.</param>
    /// <param name="category">The number of magnitude bits.</param>
    /// <param name="value">The signed difference.</param>
    void WriteDc(int pair, int category, int value);

    /// <summary>Selects the AC table for the current block.</summary>
    /// <param name="pair">The AC table index within the AC table class.</param>
    void SelectAc(int pair);

    /// <summary>Consumes an AC run and coefficient or a special AC symbol.</summary>
    /// <param name="symbol">The run and magnitude category byte.</param>
    /// <param name="value">The signed coefficient or the extra bits of an end-of-band run.</param>
    /// <param name="category">The number of extra bits.</param>
    void WriteAc(int symbol, int value, int category);

    /// <summary>Consumes raw refinement bits after any preceding Huffman symbol.</summary>
    /// <param name="bits">The bits to write, right-aligned without leading set bits.</param>
    /// <param name="length">The bit count, from 1 to 32.</param>
    void WriteBits(uint bits, int length);
}
