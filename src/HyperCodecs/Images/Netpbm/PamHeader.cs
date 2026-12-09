// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Netpbm;

/// <summary>Reads the line-oriented P7 header without allocating tuple type strings.</summary>
internal static class PamHeader
{
    /// <summary>Reads a header and leaves the remaining span at its first pixel.</summary>
    /// <param name="source">The bytes following the P7 identifier.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The declared dimensions and layout.</returns>
    /// <exception cref="InvalidDataException">The P7 identifier is not on its own line or the header is invalid.</exception>
    internal static NetpbmLayout Read(ref ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        if (!ReadLine(ref source).IsEmpty)
        {
            throw new InvalidDataException("The PAM format identifier must end its line.");
        }

        PamFields fields = default;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = ReadLine(ref source);
            if (line.SequenceEqual("ENDHDR"u8))
            {
                return ToLayout(fields);
            }

            fields = ReadField(fields, line, cancellationToken);
        }
    }

    /// <summary>Reads a complete line without consuming any byte from the next line.</summary>
    /// <param name="source">The source starting at a header line.</param>
    /// <returns>The line without leading or trailing ASCII whitespace.</returns>
    /// <exception cref="InvalidDataException">The line does not end before the source ends.</exception>
    private static ReadOnlySpan<byte> ReadLine(ref ReadOnlySpan<byte> source)
    {
        var end = source.IndexOf((byte)'\n');
        if (end < 0)
        {
            throw new InvalidDataException("The PAM header ended before ENDHDR.");
        }

        var line = NetpbmTokens.Trim(source[..end]);
        source = source[(end + 1)..];
        return line;
    }

    /// <summary>Reads a field, accepting comments and blank lines anywhere in the header.</summary>
    /// <param name="fields">The fields parsed so far.</param>
    /// <param name="line">The trimmed line.</param>
    /// <param name="cancellationToken">Cancels field parsing.</param>
    /// <returns>The accumulated fields.</returns>
    /// <exception cref="InvalidDataException">The field is unrecognized or missing a value.</exception>
    private static PamFields ReadField(PamFields fields, ReadOnlySpan<byte> line, CancellationToken cancellationToken)
    {
        if (line.IsEmpty || line[0] == (byte)'#')
        {
            return fields;
        }

        var end = line.IndexOfAny(" \t\r\v\f"u8);
        if (end < 0)
        {
            throw new InvalidDataException("A PAM header field has no value.");
        }

        var value = NetpbmTokens.Trim(line[end..]);
        return ReadNamedField(fields, line[..end], value, cancellationToken);
    }

    /// <summary>Dispatches a PAM header field by its ASCII name.</summary>
    /// <param name="fields">The fields parsed so far.</param>
    /// <param name="name">The field name.</param>
    /// <param name="value">The trimmed field value.</param>
    /// <param name="cancellationToken">Cancels field parsing.</param>
    /// <returns>The accumulated fields.</returns>
    /// <exception cref="InvalidDataException">The field name is not defined by PAM or the field's value is invalid.</exception>
    private static PamFields ReadNamedField(PamFields fields, ReadOnlySpan<byte> name, ReadOnlySpan<byte> value, CancellationToken cancellationToken)
    {
        if (name.SequenceEqual("WIDTH"u8))
        {
            return fields with { Width = ReadNumber(value, fields.Width, int.MaxValue, cancellationToken) };
        }

        if (name.SequenceEqual("HEIGHT"u8))
        {
            return fields with { Height = ReadNumber(value, fields.Height, int.MaxValue, cancellationToken) };
        }

        if (name.SequenceEqual("DEPTH"u8))
        {
            return fields with { Depth = ReadNumber(value, fields.Depth, int.MaxValue, cancellationToken) };
        }

        if (name.SequenceEqual("MAXVAL"u8))
        {
            return fields with { Maximum = ReadNumber(value, fields.Maximum, ushort.MaxValue, cancellationToken) };
        }

        return name.SequenceEqual("TUPLTYPE"u8)
            ? fields with { Tuple = ReadTuple(fields.Tuple, value) }
            : throw new InvalidDataException("The PAM header has an unknown field.");
    }

    /// <summary>Reads a required positive value and rejects a repeated declaration.</summary>
    /// <param name="source">The complete numeric value.</param>
    /// <param name="existing">The value from an earlier line, or zero.</param>
    /// <param name="maximum">The field's upper limit.</param>
    /// <param name="cancellationToken">Cancels token scanning.</param>
    /// <returns>The parsed number.</returns>
    /// <exception cref="InvalidDataException">The value is invalid or the field is repeated.</exception>
    private static int ReadNumber(ReadOnlySpan<byte> source, int existing, int maximum, CancellationToken cancellationToken)
    {
        var value = NetpbmTokens.ReadNumber(ref source, maximum, cancellationToken);
        if (existing != 0 || value == 0 || !source.IsEmpty)
        {
            throw new InvalidDataException("A PAM numeric field is invalid or repeated.");
        }

        return value;
    }

    /// <summary>Recognises the standard visual tuples.</summary>
    /// <param name="existing">The previous tuple declaration, if present.</param>
    /// <param name="value">The new tuple declaration.</param>
    /// <returns>The tuple's visual interpretation.</returns>
    private static NetpbmTuple ReadTuple(NetpbmTuple existing, ReadOnlySpan<byte> value)
    {
        // Multiple declarations form a single space-separated name, not a list of alternatives.
        return existing != NetpbmTuple.Unspecified
            ? NetpbmTuple.Unknown
            : value switch
            {
                var name when name.SequenceEqual("BLACKANDWHITE"u8) => NetpbmTuple.BlackAndWhite,
                var name when name.SequenceEqual("BLACKANDWHITE_ALPHA"u8) => NetpbmTuple.BlackAndWhiteAlpha,
                var name when name.SequenceEqual("GRAYSCALE"u8) => NetpbmTuple.Gray,
                var name when name.SequenceEqual("GRAYSCALE_ALPHA"u8) => NetpbmTuple.GrayAlpha,
                var name when name.SequenceEqual("RGB"u8) => NetpbmTuple.RedGreenBlue,
                var name when name.SequenceEqual("RGB_ALPHA"u8) => NetpbmTuple.RedGreenBlueAlpha,
                _ => NetpbmTuple.Unknown,
            };
    }

    /// <summary>Validates required fields and the declared visual layout.</summary>
    /// <param name="fields">The parsed header fields.</param>
    /// <returns>The raw raster layout.</returns>
    /// <exception cref="InvalidDataException">A required field is missing or the depth or sample range does not match the tuple type.</exception>
    private static NetpbmLayout ToLayout(PamFields fields)
    {
        if (fields.Width == 0 || fields.Height == 0 || fields.Depth == 0 || fields.Maximum == 0)
        {
            throw new InvalidDataException("The PAM header is missing a required field.");
        }

        var tuple = fields.Tuple == NetpbmTuple.Unspecified ? InferTuple(fields.Depth) : fields.Tuple;
        if (fields.Depth < MinimumDepth(tuple) || !HasValidMaximum(tuple, fields.Maximum))
        {
            throw new InvalidDataException("The PAM depth or maximum sample does not match its tuple type.");
        }

        return new(new(fields.Width, fields.Height), fields.Depth, fields.Maximum, NetpbmRasterKind.RawSamples, tuple);
    }

    /// <summary>Gets the minimum plane count for the visual interpretation.</summary>
    /// <param name="tuple">The tuple type.</param>
    /// <returns>The number of visual planes, or one for an arbitrary tuple.</returns>
    private static int MinimumDepth(NetpbmTuple tuple) => tuple switch
    {
        NetpbmTuple.Gray or NetpbmTuple.BlackAndWhite => NetpbmLayout.GrayDepth,
        NetpbmTuple.GrayAlpha or NetpbmTuple.BlackAndWhiteAlpha => NetpbmLayout.GrayAlphaDepth,
        NetpbmTuple.RedGreenBlue => NetpbmLayout.RedGreenBlueDepth,
        NetpbmTuple.RedGreenBlueAlpha => NetpbmLayout.RedGreenBlueAlphaDepth,
        _ => 1,
    };

    /// <summary>Uses the conventional channel order for unlabelled visual tuples.</summary>
    /// <param name="depth">The number of channels per pixel.</param>
    /// <returns>The conventional visual interpretation, if any.</returns>
    private static NetpbmTuple InferTuple(int depth) => depth switch
    {
        NetpbmLayout.GrayDepth => NetpbmTuple.Gray,
        NetpbmLayout.GrayAlphaDepth => NetpbmTuple.GrayAlpha,
        NetpbmLayout.RedGreenBlueDepth => NetpbmTuple.RedGreenBlue,
        NetpbmLayout.RedGreenBlueAlphaDepth => NetpbmTuple.RedGreenBlueAlpha,
        _ => NetpbmTuple.Unknown,
    };

    /// <summary>Checks the additional sample restriction on black and white tuples.</summary>
    /// <param name="tuple">The visual interpretation.</param>
    /// <param name="maximum">The maximum valid sample.</param>
    /// <returns>Whether these declarations agree.</returns>
    private static bool HasValidMaximum(NetpbmTuple tuple, int maximum) =>
        maximum == 1 || tuple is not (NetpbmTuple.BlackAndWhite or NetpbmTuple.BlackAndWhiteAlpha);

    /// <summary>Holds parsed PAM fields, with zero indicating an absent numeric field.</summary>
    /// <param name="Width">The number of columns.</param>
    /// <param name="Height">The number of rows.</param>
    /// <param name="Depth">The number of stored samples per pixel.</param>
    /// <param name="Maximum">The maximum sample.</param>
    /// <param name="Tuple">The visual interpretation declared by the header.</param>
    private readonly record struct PamFields(int Width, int Height, int Depth, int Maximum, NetpbmTuple Tuple);
}
