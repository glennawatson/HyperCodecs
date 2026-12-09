// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes arithmetic-coded text strips and symbol aggregations.</summary>
internal static class TextArithmetic
{
    /// <summary>Decodes and draws the text region using its segment's current arithmetic states.</summary>
    /// <param name="decoder">The arithmetic stream at the first strip offset.</param>
    /// <param name="settings">The text geometry and symbol rules.</param>
    /// <param name="states">The available symbols and shared arithmetic states.</param>
    /// <param name="output">The packed destination bitmap.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void Decode(
        scoped ref ArithmeticDecoder decoder,
        in TextSettings settings,
        scoped TextStates states,
        scoped Span<byte> output,
        CancellationToken cancellationToken)
    {
        output.Fill(settings.Black ? byte.MaxValue : (byte)0);
        var initial = ArithmeticIntegers.ReadRequired(ref decoder, states.Integers, IntegerContext.Strip);
        var cursor = new StripCursor(ValidateCoordinate(-(long)initial * settings.StripSize), 0, 0);
        while (cursor.Count < settings.Instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cursor = ReadStrip(ref decoder, settings, states, output, cursor, cancellationToken);
        }
    }

    /// <summary>Reads an identifier and locates the corresponding available symbol.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="states">The symbols available in this operation.</param>
    /// <returns>The symbol bitmap.</returns>
    /// <exception cref="InvalidDataException">The identifier does not select an available symbol.</exception>
    internal static SymbolBitmap ReadSymbol(scoped ref ArithmeticDecoder decoder, scoped TextStates states)
    {
        var index = ArithmeticSymbolIdentifiers.Read(ref decoder, states.Identifiers);
        if ((uint)index >= (uint)states.Symbols.Length)
        {
            throw new InvalidDataException("The JBIG2 text instance refers to an unavailable symbol.");
        }

        return states.Symbols[index];
    }

    /// <summary>Decodes a refinement of an existing symbol into a new, caller-owned rental.</summary>
    /// <param name="decoder">The arithmetic stream at the first refinement pixel.</param>
    /// <param name="original">The symbol used for reference.</param>
    /// <param name="geometry">The refined dimensions and reference origin.</param>
    /// <param name="settings">The refinement template settings.</param>
    /// <param name="contexts">The shared refinement probability states.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The refined bitmap and its rental.</returns>
    internal static SymbolBitmap Refine(
        scoped ref ArithmeticDecoder decoder,
        SymbolBitmap original,
        RefinementGeometry geometry,
        RefinementSettings settings,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        // Only cancellation can interrupt the refinement, and a rental that is not returned to the pool is simply replaced later.
        var bitmap = SymbolBitmap.Rent(geometry.Size);
        RefinementBitmaps.Decode(ref decoder, geometry, settings, bitmap.Pixels, original.Pixels, contexts, cancellationToken);
        return bitmap;
    }

    /// <summary>Checks that a signed page or symbol coordinate fits the format's range.</summary>
    /// <param name="value">The coordinate after adding a coded delta.</param>
    /// <returns>The coordinate in its signed range.</returns>
    /// <exception cref="InvalidDataException">A coordinate exceeds the signed integer range.</exception>
    internal static int ValidateCoordinate(long value)
    {
        if (value is < int.MinValue or > int.MaxValue)
        {
            throw new InvalidDataException("A JBIG2 text coordinate exceeds its signed range.");
        }

        return (int)value;
    }

    /// <summary>Converts a strip position to top-left page coordinates for the selected reference corner.</summary>
    /// <param name="symbol">The symbol bitmap.</param>
    /// <param name="settings">The text geometry and symbol rules.</param>
    /// <param name="point">The coded strip coordinates before the symbol's extent is added.</param>
    /// <param name="output">The packed text region.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The primary-axis advance for the next symbol.</returns>
    internal static int DrawInstance(SymbolBitmap symbol, in TextSettings settings, TextPoint point, Span<byte> output, CancellationToken cancellationToken)
    {
        // When the reference corner is at the far end of S, its offset cancels the pre-placement adjustment.
        var x = settings.Transposed ? (long)point.Across - (settings.Right ? symbol.Size.Width - 1 : 0) : point.Along;
        var y = settings.Transposed ? point.Along : (long)point.Across - (settings.Bottom ? symbol.Size.Height - 1 : 0);
        SymbolComposition.Draw(symbol, new(x, y, settings.Operation), settings.Size, output, cancellationToken);
        return (settings.Transposed ? symbol.Size.Height : symbol.Size.Width) - 1;
    }

    /// <summary>Reads one nonempty strip and its concluding out-of-band symbol.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="settings">The text geometry and symbol rules.</param>
    /// <param name="states">The symbols and arithmetic states.</param>
    /// <param name="output">The packed destination bitmap.</param>
    /// <param name="cursor">The position and instance count after the prior strip.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The strip coordinates and completed instance count.</returns>
    /// <exception cref="InvalidDataException">The strip encodes more instances than the segment declares.</exception>
    private static StripCursor ReadStrip(
        scoped ref ArithmeticDecoder decoder,
        in TextSettings settings,
        scoped TextStates states,
        scoped Span<byte> output,
        StripCursor cursor,
        CancellationToken cancellationToken)
    {
        var stripDelta = ArithmeticIntegers.ReadRequired(ref decoder, states.Integers, IntegerContext.Strip);
        var stripAcross = ValidateCoordinate(cursor.StripAcross + ((long)stripDelta * settings.StripSize));
        var firstDelta = ArithmeticIntegers.ReadRequired(ref decoder, states.Integers, IntegerContext.First);
        var firstAlong = ValidateCoordinate((long)cursor.FirstAlong + firstDelta);
        var along = firstAlong;
        var count = cursor.Count;
        while (count < settings.Instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var across = ValidateCoordinate((long)stripAcross + ReadWithinStrip(ref decoder, settings.StripSize, states.Integers));
            var advance = ReadInstance(ref decoder, settings, states, new(along, across), output, cancellationToken);
            count++;
            var delta = ArithmeticIntegers.Read(ref decoder, states.Integers, IntegerContext.Next);
            if (delta is not { } offset)
            {
                return new(stripAcross, firstAlong, count);
            }

            along = ValidateCoordinate((long)along + advance + offset + settings.DeltaAlong);
        }

        throw new InvalidDataException("The JBIG2 text strip exceeds the declared symbol instance count.");
    }

    /// <summary>Reads a symbol offset within its strip.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="stripSize">The number of positions in the strip.</param>
    /// <param name="integerStates">The arithmetic integer states.</param>
    /// <returns>The selected position within the strip.</returns>
    /// <exception cref="InvalidDataException">The offset is not within the strip.</exception>
    private static int ReadWithinStrip(scoped ref ArithmeticDecoder decoder, int stripSize, scoped Span<byte> integerStates)
    {
        if (stripSize == 1)
        {
            return 0;
        }

        var offset = ArithmeticIntegers.ReadRequired(ref decoder, integerStates, IntegerContext.WithinStrip);
        if ((uint)offset >= (uint)stripSize)
        {
            throw new InvalidDataException("A JBIG2 symbol lies outside its text strip.");
        }

        return offset;
    }

    /// <summary>Decodes a symbol instance and draws its original or refined bitmap.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="settings">The text geometry and symbol rules.</param>
    /// <param name="states">The symbols and arithmetic states.</param>
    /// <param name="point">The coded strip coordinates.</param>
    /// <param name="output">The packed destination bitmap.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The advance before the next symbol, excluding its encoded delta.</returns>
    private static int ReadInstance(
        scoped ref ArithmeticDecoder decoder,
        in TextSettings settings,
        scoped TextStates states,
        TextPoint point,
        scoped Span<byte> output,
        CancellationToken cancellationToken)
    {
        var original = ReadSymbol(ref decoder, states);
        if (settings.Refinement is not { } settingsForRefinement || !ReadRefinementFlag(ref decoder, states.Integers))
        {
            return DrawInstance(original, settings, point, output, cancellationToken);
        }

        var geometry = ReadRefinementGeometry(ref decoder, original.Size, states.Integers);
        var refined = Refine(ref decoder, original, geometry, settingsForRefinement, states.Refinements, cancellationToken);
        try
        {
            return DrawInstance(refined, settings, point, output, cancellationToken);
        }
        finally
        {
            refined.Release();
        }
    }

    /// <summary>Reads the binary refinement indicator from its integer context.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="integers">The arithmetic integer states.</param>
    /// <returns>True if this instance replaces its symbol with a refined bitmap.</returns>
    /// <exception cref="InvalidDataException">The indicator is not zero or one.</exception>
    private static bool ReadRefinementFlag(scoped ref ArithmeticDecoder decoder, scoped Span<byte> integers)
    {
        var flag = ArithmeticIntegers.ReadRequired(ref decoder, integers, IntegerContext.Refined);
        if (flag is not (0 or 1))
        {
            throw new InvalidDataException("A JBIG2 symbol refinement flag is not binary.");
        }

        return flag == 1;
    }

    /// <summary>Reads dimensions and locations relative to the unrefined symbol.</summary>
    /// <param name="decoder">The arithmetic stream.</param>
    /// <param name="original">The original symbol dimensions.</param>
    /// <param name="integers">The arithmetic integer states.</param>
    /// <returns>The refinement geometry.</returns>
    private static RefinementGeometry ReadRefinementGeometry(scoped ref ArithmeticDecoder decoder, ImageSize original, scoped Span<byte> integers)
    {
        var deltaWidth = ArithmeticIntegers.ReadRequired(ref decoder, integers, IntegerContext.RefinedWidth);
        var deltaHeight = ArithmeticIntegers.ReadRequired(ref decoder, integers, IntegerContext.RefinedHeight);
        var deltaX = ArithmeticIntegers.ReadRequired(ref decoder, integers, IntegerContext.RefinedX);
        var deltaY = ArithmeticIntegers.ReadRequired(ref decoder, integers, IntegerContext.RefinedY);
        return RefinementGeometry.FromDeltas(original, deltaWidth, deltaHeight, deltaX, deltaY);
    }

    /// <summary>The text position after a strip has been drawn.</summary>
    /// <param name="StripAcross">The secondary coordinate of the strip.</param>
    /// <param name="FirstAlong">The primary coordinate of the first symbol of the strip.</param>
    /// <param name="Count">The total number of instances drawn so far.</param>
    private readonly record struct StripCursor(int StripAcross, int FirstAlong, int Count);
}
