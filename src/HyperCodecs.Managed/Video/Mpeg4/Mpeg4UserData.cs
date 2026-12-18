// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>
/// Reads the encoder identification that some encoders put in user data. A DivX string can mark a stream whose
/// bidirectional pictures are packed into the packet of the picture before them.
/// </summary>
internal static class Mpeg4UserData
{
    /// <summary>The longest user data string that is inspected.</summary>
    private const int MaximumLength = 255;

    /// <summary>The byte that marks a packed stream at the end of a DivX identification.</summary>
    private const byte PackedMarker = (byte)'p';

    /// <summary>Gets the prefix of a DivX identification.</summary>
    private static ReadOnlySpan<byte> Prefix => "DivX"u8;

    /// <summary>Gets the text between the version and the build in the long form of a DivX identification.</summary>
    private static ReadOnlySpan<byte> LongSeparator => "Build"u8;

    /// <summary>Tells whether user data is the identification of a DivX stream that packs its bidirectional pictures.</summary>
    /// <param name="data">The user data bytes, up to the next start code.</param>
    /// <returns>
    /// <see langword="true"/> for a packed stream, <see langword="false"/> for a DivX stream that is not packed,
    /// or <see langword="null"/> when the data is not a DivX identification.
    /// </returns>
    internal static bool? IsDivxPacked(ReadOnlySpan<byte> data)
    {
        var text = data.Length > MaximumLength ? data[..MaximumLength] : data;
        var zero = text.IndexOf((byte)0);
        text = zero < 0 ? text : text[..zero];
        if (!text.StartsWith(Prefix))
        {
            return null;
        }

        var rest = text[Prefix.Length..];
        var digits = CountDigits(rest);
        if (digits == 0)
        {
            return null;
        }

        rest = rest[digits..];
        rest = rest.StartsWith(LongSeparator) ? rest[LongSeparator.Length..] : TrimShortSeparator(rest);
        var buildDigits = CountDigits(rest);
        if (buildDigits == 0)
        {
            return null;
        }

        rest = rest[buildDigits..];
        return !rest.IsEmpty && rest[0] == PackedMarker;
    }

    /// <summary>Removes the lowercase b that separates the version from the build in the short form.</summary>
    /// <param name="text">The text after the version.</param>
    /// <returns>The text after the separator, or an empty span when the separator is missing.</returns>
    private static ReadOnlySpan<byte> TrimShortSeparator(ReadOnlySpan<byte> text) =>
        !text.IsEmpty && text[0] == (byte)'b' ? text[1..] : default;

    /// <summary>Counts the decimal digits at the start of the text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The number of digits.</returns>
    private static int CountDigits(ReadOnlySpan<byte> text)
    {
        var count = 0;
        while (count < text.Length && text[count] is >= (byte)'0' and <= (byte)'9')
        {
            count++;
        }

        return count;
    }
}
