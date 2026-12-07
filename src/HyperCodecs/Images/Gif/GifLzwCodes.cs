// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Gif;

/// <summary>Reads consecutive LZW codes across GIF sub-block boundaries.</summary>
internal ref struct GifLzwCodes
{
    /// <summary>The bits in one input byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The stream after the current sub-block.</summary>
    private GifBlocks _blocks;

    /// <summary>The unread bytes of the current sub-block.</summary>
    private ReadOnlySpan<byte> _subBlock;

    /// <summary>The buffered bits, least-significant bit first.</summary>
    private ulong _bits;

    /// <summary>The number of buffered bits.</summary>
    private int _bitCount;

    /// <summary>Whether the data terminator has already been consumed.</summary>
    private bool _terminated;

    /// <summary>Initializes a new instance of the <see cref="GifLzwCodes"/> struct.</summary>
    /// <param name="blocks">The stream at its first image data sub-block.</param>
    internal GifLzwCodes(GifBlocks blocks) => _blocks = blocks;

    /// <summary>Reads the next LZW symbol at the current code width.</summary>
    /// <param name="width">The number of bits in the symbol.</param>
    /// <param name="cancellationToken">Cancels decoding when moving to another sub-block.</param>
    /// <param name="code">The symbol, if one remains.</param>
    /// <returns>Whether the data contains another complete symbol.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryRead(int width, CancellationToken cancellationToken, out int code)
    {
        if (_bitCount < width)
        {
            if (_subBlock.Length >= sizeof(uint))
            {
                _bits |= (ulong)BinaryPrimitives.ReadUInt32LittleEndian(_subBlock) << _bitCount;
                _bitCount += ByteBits * sizeof(uint);
                _subBlock = _subBlock[sizeof(uint)..];
            }
            else if (!Refill(width, cancellationToken))
            {
                code = 0;
                return false;
            }
        }

        code = (int)_bits & ((1 << width) - 1);
        _bits >>= width;
        _bitCount -= width;
        return true;
    }

    /// <summary>Discards any padding after the LZW end code and consumes the image data terminator.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The stream after the image data.</returns>
    internal GifBlocks Finish(CancellationToken cancellationToken)
    {
        if (!_terminated)
        {
            _blocks.SkipSubBlocks(cancellationToken);
        }

        return _blocks;
    }

    /// <summary>Loads bytes across a sub-block boundary or near the end of a sub-block.</summary>
    /// <param name="width">The number of bits needed.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>Whether a complete symbol can be read.</returns>
    private bool Refill(int width, CancellationToken cancellationToken)
    {
        while (_bitCount < width)
        {
            if (_subBlock.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _subBlock = _blocks.ReadSubBlock();
                if (_subBlock.IsEmpty)
                {
                    _terminated = true;
                    return false;
                }
            }

            _bits |= (ulong)_subBlock[0] << _bitCount;
            _subBlock = _subBlock[1..];
            _bitCount += ByteBits;
        }

        return true;
    }
}
