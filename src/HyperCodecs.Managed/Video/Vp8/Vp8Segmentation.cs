// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Owns the segment map and feature values retained across VP8 frames.</summary>
internal sealed class Vp8Segmentation
{
    /// <summary>The maximum number of coded segments.</summary>
    internal const int Count = 4;

    /// <summary>The number of bits in a segment quantizer magnitude.</summary>
    private const int QuantizerBits = 7;

    /// <summary>The number of bits in a segment filter-level magnitude.</summary>
    private const int FilterBits = 6;

    /// <summary>The number of bits in an explicitly coded probability.</summary>
    private const int ProbabilityBits = 8;

    /// <summary>The decoded segment for each macroblock in raster order.</summary>
    private readonly byte[] _map;

    /// <summary>The quantizer override or offset for each segment.</summary>
    private readonly int[] _quantizer = new int[Count];

    /// <summary>The strength override or offset for each segment.</summary>
    private readonly int[] _filter = new int[Count];

    /// <summary>The probabilities for the segment selection tree.</summary>
    private readonly byte[] _probabilities = new byte[Count - 1];

    /// <summary>Whether the features replace the frame defaults instead of adjusting them.</summary>
    private bool _absolute;

    /// <summary>Whether the current frame transmits segment assignments.</summary>
    private bool _updateMap;

    /// <summary>Whether segmentation applies to this frame.</summary>
    private bool _enabled;

    /// <summary>Initializes a new instance of the <see cref="Vp8Segmentation"/> class.</summary>
    /// <param name="blocks">The number of macroblocks in the coded frame.</param>
    internal Vp8Segmentation(int blocks) => _map = new byte[blocks];

    /// <summary>Resets segmentation state at the start of a keyframe.</summary>
    internal void Reset()
    {
        _map.AsSpan().Clear();
        _quantizer.AsSpan().Clear();
        _filter.AsSpan().Clear();
        _probabilities.AsSpan().Fill(byte.MaxValue);
        _absolute = false;
    }

    /// <summary>Reads the optional map probabilities and the segment feature adjustments.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    internal void Read(scoped ref Vp8Boolean bits)
    {
        _enabled = bits.Flag();
        _updateMap = _enabled && bits.Flag();
        if (!_enabled)
        {
            return;
        }

        if (bits.Flag())
        {
            _absolute = bits.Flag();
            ReadFeatures(ref bits, _quantizer, QuantizerBits);
            ReadFeatures(ref bits, _filter, FilterBits);
        }

        if (_updateMap)
        {
            for (var index = 0; index < _probabilities.Length; index++)
            {
                _probabilities[index] = bits.Flag() ? (byte)bits.Literal(ProbabilityBits) : byte.MaxValue;
            }
        }
    }

    /// <summary>Reads or reuses the macroblock's segment index.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="macroblock">The macroblock index in raster order.</param>
    /// <returns>The active segment number.</returns>
    internal int ReadIndex(scoped ref Vp8Boolean bits, int macroblock)
    {
        if (_updateMap)
        {
            var pair = bits.Read(_probabilities[0]);
            _map[macroblock] = (byte)((pair << 1) + bits.Read(_probabilities[pair + 1]));
        }

        return _enabled ? _map[macroblock] : 0;
    }

    /// <summary>Applies the segment feature to the frame quantizer.</summary>
    /// <param name="segment">The macroblock's segment index.</param>
    /// <param name="frame">The frame-level value before applying segmentation.</param>
    /// <returns>The resolved segment quantizer index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Quantizer(int segment, int frame) => Adjust(frame, _quantizer[segment]);

    /// <summary>Applies the segment feature to the frame filter level.</summary>
    /// <param name="segment">The macroblock's segment index.</param>
    /// <param name="frame">The frame-level value before applying segmentation.</param>
    /// <returns>The resolved segment filter level.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Filter(int segment, int frame) => Adjust(frame, _filter[segment]);

    /// <summary>Reads signed segment features, assigning zero to omitted fields.</summary>
    /// <param name="bits">The current position in the boolean-coded partition.</param>
    /// <param name="features">The destination for signed segment feature values.</param>
    /// <param name="magnitudeBits">The number of bits storing each feature's magnitude.</param>
    private static void ReadFeatures(scoped ref Vp8Boolean bits, scoped Span<int> features, int magnitudeBits)
    {
        for (var index = 0; index < features.Length; index++)
        {
            features[index] = bits.OptionalSigned(magnitudeBits);
        }
    }

    /// <summary>Resolves an absolute feature or a signed adjustment against the frame default.</summary>
    /// <param name="frame">The frame-level value before applying segmentation.</param>
    /// <param name="feature">The segment feature value or delta.</param>
    /// <returns>The segment feature applied to the frame default.</returns>
    private int Adjust(int frame, int feature)
    {
        if (!_enabled)
        {
            return frame;
        }

        return _absolute ? feature : frame + feature;
    }
}
