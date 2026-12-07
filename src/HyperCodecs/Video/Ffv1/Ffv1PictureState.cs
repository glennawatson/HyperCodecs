// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Owns the reused packet scratch and adaptive state of one FFV1 decoder.</summary>
internal sealed class Ffv1PictureState
{
    /// <summary>The word width of the covered-cell bitset.</summary>
    private const int WordBits = 32;

    /// <summary>Reusable adaptive models, assigned to slice locations at each keyframe.</summary>
    private readonly List<Ffv1SliceContext> _contexts = [];

    /// <summary>Associates starting grid cells with their adaptive models.</summary>
    private readonly Dictionary<int, int> _contextIndices = [];

    /// <summary>The bitset of cells already visited in this frame.</summary>
    private readonly uint[] _seen;

    /// <summary>A single model for configurations where no model can survive a slice.</summary>
    private readonly Ffv1SliceContext? _intra;

    /// <summary>The bytes held in the decoder's adaptive model arrays.</summary>
    private int _retainedModelBytes;

    /// <summary>Initializes a new instance of the <see cref="Ffv1PictureState"/> class.</summary>
    /// <param name="configuration">The stream configuration.</param>
    /// <param name="width">The maximum row width.</param>
    internal Ffv1PictureState(Ffv1DecodingConfiguration configuration, int width)
    {
        var cells = configuration.Grid.Columns * configuration.Grid.Rows;
        _seen = new uint[((cells - 1) / WordBits) + 1];
        _intra = configuration.Intra ? new() : null;
        Zeros = configuration.BitsPerSample == VideoFrame.ByteSampleBits ? new byte[width] : [];
        WideZeros = configuration.BitsPerSample > VideoFrame.ByteSampleBits ? new ushort[width] : [];
    }

    /// <summary>Gets the zero samples at the top border of a slice.</summary>
    internal byte[] Zeros { get; }

    /// <summary>Gets the high-precision zero samples at the top border of a slice.</summary>
    internal ushort[] WideZeros { get; }

    /// <summary>Gets reusable storage for the current packet's slice offsets.</summary>
    internal List<Ffv1PacketSlicesPacketSlice> Slices { get; } = [];

    /// <summary>Starts tracking a frame's coverage and contexts.</summary>
    /// <param name="keyframe">Whether to reset the mapping from slices to contexts.</param>
    internal void Begin(bool keyframe)
    {
        _seen.AsSpan().Clear();
        if (keyframe)
        {
            _contextIndices.Clear();
        }
    }

    /// <summary>Tracks coverage and returns the model to use for a slice.</summary>
    /// <param name="grid">The configured grid.</param>
    /// <param name="region">The decoded slice rectangle.</param>
    /// <param name="keyframe">Whether the probabilities start from their initial values.</param>
    /// <returns>The model for the slice.</returns>
    /// <exception cref="InvalidDataException">A slice overlaps another or lacks a matching predecessor.</exception>
    internal Ffv1SliceContext Visit(Ffv1SliceGrid grid, Ffv1SliceRegion region, bool keyframe)
    {
        MarkCells(grid, region);
        if (_intra is not null)
        {
            _intra.Reset();
            return _intra;
        }

        var origin = (region.Row * grid.Columns) + region.Column;
        if (!keyframe)
        {
            if (!_contextIndices.TryGetValue(origin, out var predecessor) || _contexts[predecessor].Region != region)
            {
                throw new InvalidDataException("A non-key FFV1 slice does not match a slice in the preceding picture.");
            }

            return _contexts[predecessor];
        }

        var next = _contextIndices.Count;
        _contextIndices.Add(origin, next);
        if (next == _contexts.Count)
        {
            _contexts.Add(new());
        }

        var context = _contexts[next];
        context.Region = region;
        context.Reset();
        return context;
    }

    /// <summary>Gets the initialized probability model while tracking retained storage.</summary>
    /// <param name="context">The slice's two plane models.</param>
    /// <param name="set">The selected quantizer.</param>
    /// <param name="chroma">Whether to use the shared Cb and Cr model.</param>
    /// <returns>The state bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<byte> Prepare(Ffv1SliceContext context, Ffv1QuantizationSet set, bool chroma) => context.Prepare(set, chroma, ref _retainedModelBytes);

    /// <summary>Gets the slice's initialized Rice models while tracking retained storage.</summary>
    /// <param name="context">The slice's two plane models.</param>
    /// <param name="set">The selected quantizer.</param>
    /// <param name="chroma">Whether to use the shared Cb and Cr model.</param>
    /// <returns>The adaptive Rice models.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<Ffv1RiceState> PrepareRice(Ffv1SliceContext context, Ffv1QuantizationSet set, bool chroma) => context.PrepareRice(set, chroma, ref _retainedModelBytes);

    /// <summary>Marks each occupied cell once.</summary>
    /// <param name="grid">The configured grid.</param>
    /// <param name="region">The validated slice rectangle.</param>
    /// <exception cref="InvalidDataException">A cell is already occupied.</exception>
    private void MarkCells(Ffv1SliceGrid grid, Ffv1SliceRegion region)
    {
        for (var row = region.Row; row < region.Row + region.Rows; row++)
        {
            var index = (row * grid.Columns) + region.Column;
            for (var end = index + region.Columns; index < end; index++)
            {
                var mask = 1U << (index % WordBits);
                ref var occupied = ref _seen[index / WordBits];
                if ((occupied & mask) != 0)
                {
                    throw new InvalidDataException("Two FFV1 slices occupy the same cell.");
                }

                occupied |= mask;
            }
        }
    }
}
