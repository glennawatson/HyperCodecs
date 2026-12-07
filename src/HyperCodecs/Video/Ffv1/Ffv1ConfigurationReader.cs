// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>Reads the FFV1 version 3 Configuration Record defined by RFC 9043 §§4.2 and 4.3.</summary>
internal static class Ffv1ConfigurationReader
{
    /// <summary>The supported configuration version.</summary>
    private const int Version = 3;

    /// <summary>The first stable micro version.</summary>
    private const int Stable = 4;

    /// <summary>The coder using Golomb-Rice codes for sample differences.</summary>
    private const int RiceCoder = 0;

    /// <summary>The range coder with default transitions.</summary>
    private const int DefaultCoder = 1;

    /// <summary>The range coder with custom transitions.</summary>
    private const int CustomCoder = 2;

    /// <summary>The maximum count of quantization sets under §4.2.13.</summary>
    private const int QuantizerLimit = 8;

    /// <summary>The largest exponent needed for any supported grid axis.</summary>
    private const int GridExponent = 13;

    /// <summary>The exponent limit for small fields.</summary>
    private const int HeaderExponent = 7;

    /// <summary>Validates the record, expands its coding tables, and returns the packet layout.</summary>
    /// <param name="source">The complete codec configuration including its CRC.</param>
    /// <param name="width">The luma width from the container.</param>
    /// <param name="height">The luma height from the container.</param>
    /// <returns>The configuration and probability tables.</returns>
    /// <exception cref="NotSupportedException">The format cannot be decoded by this implementation.</exception>
    /// <exception cref="InvalidDataException">The configuration is invalid.</exception>
    internal static Ffv1DecodingConfiguration Read(ReadOnlySpan<byte> source, int width, int height)
    {
        if (width is < 1 or > Ffv1SliceGrid.MaximumDimension || height is < 1 or > Ffv1SliceGrid.MaximumDimension)
        {
            throw new NotSupportedException("The FFV1 frame dimensions are not supported.");
        }

        if (source.Length <= sizeof(uint) || Ffv1Parity.Append(source, 0) != 0)
        {
            throw new InvalidDataException("The FFV1 configuration CRC is invalid.");
        }

        var reader = new Ffv1RangeReader(source[..^sizeof(uint)], Ffv1RangeStates.DefaultPairs);
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        var coder = ReadVersionAndCoder(ref reader, states, out var custom);
        var color = ReadColor(ref reader, states, coder);
        var grid = ReadGrid(ref reader, states, width, height);
        var quantizers = ReadQuantizers(ref reader, states);
        var parity = reader.ReadInteger(states, signed: false, HeaderExponent);
        var intra = reader.ReadInteger(states, signed: false, HeaderExponent);
        if (parity > 1 || intra > 1 || !reader.IsValid)
        {
            throw new InvalidDataException("The FFV1 configuration flags are invalid.");
        }

        return new(grid, color.Chroma, color.HorizontalShift, color.VerticalShift, color.BitsPerSample, parity != 0, intra != 0, coder == RiceCoder, custom, quantizers);
    }

    /// <summary>Reads the stream version and the entropy coder declared in RFC 9043 §4.2.3.</summary>
    /// <param name="reader">The arithmetic decoder using default states.</param>
    /// <param name="states">The configuration's symbol models.</param>
    /// <param name="transitions">Receives the custom probability transitions, when present.</param>
    /// <returns>The declared coder.</returns>
    /// <exception cref="NotSupportedException">The stream uses an unsupported version or entropy coder.</exception>
    private static int ReadVersionAndCoder(ref Ffv1RangeReader reader, scoped Span<byte> states, out ushort[]? transitions)
    {
        if (reader.ReadInteger(states, signed: false, HeaderExponent) != Version || reader.ReadInteger(states, signed: false, HeaderExponent) < Stable)
        {
            throw new NotSupportedException("The decoder requires a stable FFV1 version 3 configuration.");
        }

        var coder = reader.ReadInteger(states, signed: false, HeaderExponent);
        if (coder is not (RiceCoder or DefaultCoder or CustomCoder))
        {
            throw new NotSupportedException("The FFV1 entropy coder is not supported.");
        }

        transitions = coder == CustomCoder ? ReadTransitionTable(ref reader, states) : null;
        return coder;
    }

    /// <summary>Reads range transition deltas in RFC 9043 §4.2.4.</summary>
    /// <param name="reader">The arithmetic decoder using default states.</param>
    /// <param name="states">The configuration's symbol models.</param>
    /// <returns>The packed transition table.</returns>
    /// <exception cref="InvalidDataException">A custom transition is outside the byte range.</exception>
    private static ushort[] ReadTransitionTable(ref Ffv1RangeReader reader, scoped Span<byte> states)
    {
        Span<byte> table = stackalloc byte[Ffv1RangeStates.StateCount];
        table[0] = 0;
        var defaults = Ffv1RangeStates.AfterOne;
        for (var index = 1; index < table.Length; index++)
        {
            var value = defaults[index] + reader.ReadInteger(states, signed: true, HeaderExponent);
            if ((uint)value > byte.MaxValue || !reader.IsValid)
            {
                throw new InvalidDataException("An FFV1 probability transition is invalid.");
            }

            table[index] = (byte)value;
        }

        return Ffv1RangeStates.Pack(table);
    }

    /// <summary>Reads the pixel format of the stream.</summary>
    /// <param name="reader">The configuration's arithmetic decoder.</param>
    /// <param name="states">The configuration's symbol models.</param>
    /// <param name="coder">The declared entropy coder.</param>
    /// <returns>The coded color planes and output subsampling.</returns>
    /// <exception cref="NotSupportedException">The stream uses a pixel format this decoder does not reconstruct.</exception>
    private static ColorLayout ReadColor(ref Ffv1RangeReader reader, scoped Span<byte> states, int coder)
    {
        var color = reader.ReadInteger(states, signed: false, HeaderExponent);
        var rawDepth = reader.ReadInteger(states, signed: false, HeaderExponent);
        var depth = rawDepth == 0 ? VideoFrame.ByteSampleBits : rawDepth;
        var chroma = reader.ReadBit(ref states[0]);
        var horizontal = reader.ReadInteger(states, signed: false, HeaderExponent);
        var vertical = reader.ReadInteger(states, signed: false, HeaderExponent);
        var extraPlane = reader.ReadBit(ref states[0]);
        ValidateColor(depth, color, extraPlane, coder);
        if (chroma && (horizontal > 1 || vertical > 1))
        {
            throw new NotSupportedException("The FFV1 chroma subsampling is not supported.");
        }

        return chroma ? new(true, horizontal, vertical, depth) : new(false, 1, 1, depth);
    }

    /// <summary>Checks whether the declared sample depth, color space and coder can be combined.</summary>
    /// <param name="depth">The sample precision.</param>
    /// <param name="color">The declared color space.</param>
    /// <param name="extraPlane">Whether the file includes an extra plane.</param>
    /// <param name="coder">The declared entropy coder.</param>
    /// <exception cref="NotSupportedException">The declared color format is not supported.</exception>
    private static void ValidateColor(int depth, int color, bool extraPlane, int coder)
    {
        if (color != 0 || depth is < VideoFrame.ByteSampleBits or > Ffv1WideSamples.MaximumBits || extraPlane)
        {
            throw new NotSupportedException("The decoder supports 8- to 16-bit grayscale and YCbCr without an extra plane.");
        }

        if (depth > VideoFrame.ByteSampleBits && coder == RiceCoder)
        {
            throw new NotSupportedException("High-precision FFV1 requires range coding in this decoder.");
        }
    }

    /// <summary>Reads the grid and bounds its cells by the frame dimensions.</summary>
    /// <param name="reader">The configuration's arithmetic decoder.</param>
    /// <param name="states">The configuration's symbol models.</param>
    /// <param name="width">The frame width.</param>
    /// <param name="height">The frame height.</param>
    /// <returns>The slice grid.</returns>
    /// <exception cref="InvalidDataException">The slice grid cannot fit in the image.</exception>
    private static Ffv1SliceGrid ReadGrid(ref Ffv1RangeReader reader, scoped Span<byte> states, int width, int height)
    {
        var columns = reader.ReadInteger(states, signed: false, GridExponent) + 1;
        var rows = reader.ReadInteger(states, signed: false, GridExponent) + 1;
        if (columns > width || rows > height)
        {
            throw new InvalidDataException("The FFV1 slice grid exceeds the frame size.");
        }

        return new(columns, rows);
    }

    /// <summary>Reads the quantization sets and their optional initial range states.</summary>
    /// <param name="reader">The configuration's arithmetic decoder.</param>
    /// <param name="states">The configuration's symbol models.</param>
    /// <returns>The configured sets, in index order.</returns>
    /// <exception cref="InvalidDataException">The count exceeds the limits of the format.</exception>
    private static Ffv1QuantizationSet[] ReadQuantizers(ref Ffv1RangeReader reader, scoped Span<byte> states)
    {
        var count = reader.ReadInteger(states, signed: false, HeaderExponent);
        if (count is < 1 or > QuantizerLimit)
        {
            throw new InvalidDataException("The FFV1 quantization set count is invalid.");
        }

        var sets = new Ffv1QuantizationSet[count];
        for (var index = 0; index < sets.Length; index++)
        {
            sets[index] = Ffv1QuantizationReader.Read(ref reader);
        }

        for (var index = 0; index < sets.Length; index++)
        {
            if (reader.ReadBit(ref states[0]))
            {
                sets[index] = Ffv1QuantizationReader.ReadInitialStates(ref reader, sets[index]);
            }
        }

        return sets;
    }

    /// <summary>The coded chroma layout to use in the output frame.</summary>
    /// <param name="Chroma">Whether both color difference planes are coded.</param>
    /// <param name="HorizontalShift">The horizontal subsampling exponent.</param>
    /// <param name="VerticalShift">The vertical subsampling exponent.</param>
    /// <param name="BitsPerSample">The precision of each stored sample.</param>
    private readonly record struct ColorLayout(bool Chroma, int HorizontalShift, int VerticalShift, int BitsPerSample);
}
