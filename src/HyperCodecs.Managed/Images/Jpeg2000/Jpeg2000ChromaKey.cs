// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reads and writes native JPX colour-key values (T.801 M.11.7.6).</summary>
internal static class Jpeg2000ChromaKey
{
    /// <summary>The OPCT mode for a transparent colour.</summary>
    internal const byte OpacityType = 2;

    /// <summary>The OPCT mode and channel count before the native values.</summary>
    internal const int PrefixBytes = sizeof(ushort);

    /// <summary>Validates or copies the opacity key in the mapped channels' native precisions.</summary>
    /// <param name="key">The key sample payload after the channel count.</param>
    /// <param name="metadata">The direct and palette-indexed channel precisions.</param>
    /// <param name="destination">The exact number of key samples, or empty to validate without copying.</param>
    /// <param name="token">Cancels reading between key samples.</param>
    /// <exception cref="InvalidDataException">The key contains extra sample data.</exception>
    internal static void Read(ReadOnlySpan<byte> key, scoped in Jpeg2000FileMetadata metadata, Span<long> destination, CancellationToken token)
    {
        Span<Jpeg2000SamplePrecision> initial = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        using var buffer = new Jpeg2000LayerBuffer<Jpeg2000SamplePrecision>(initial);
        scoped Span<Jpeg2000SamplePrecision> precisions = [];
        var source = metadata.Codestream;
        if (!key.IsEmpty && (Jpeg2000Header.HasCapability(source, Jpeg2000NonlinearityMarker.Capability)
            || Jpeg2000Header.HasCapability(source, Jpeg2000DecorrelationMarkers.Capability)))
        {
            precisions = buffer.Scratch(metadata.Components);
            var layout = Jpeg2000Header.ReadSize(source);
            if (layout.HasDecorrelation)
            {
                var depths = Jpeg2000DecorrelationImage.ReadDepths(source, layout, token);
                Jpeg2000DecorrelationImage.ReadPrecisions(source, layout, depths, precisions, Jpeg2000SamplePrecision.MaximumDeclaredBits, token);
            }
            else
            {
                Jpeg2000NonlinearPlanes.ReadPrecisions(source, layout, precisions, Jpeg2000SamplePrecision.MaximumDeclaredBits, token);
            }
        }

        for (var channel = 0; channel < metadata.ChromaKeyValues; channel++)
        {
            token.ThrowIfCancellationRequested();
            var value = ReadValue(ref key, GetKeyPrecision(in metadata, precisions, channel));
            if (!destination.IsEmpty)
            {
                destination[channel] = value;
            }
        }

        if (!key.IsEmpty)
        {
            throw new InvalidDataException("A JPX chroma key contains extra bytes.");
        }
    }

    /// <summary>Validates a requested colour key and gives its complete OPCT payload size.</summary>
    /// <param name="wrapper">The target file format and opacity options.</param>
    /// <param name="planes">The validated source components.</param>
    /// <param name="reversible">Whether the encoder preserves each sample exactly.</param>
    /// <param name="token">Cancels checking the key values.</param>
    /// <returns>Zero if no key was supplied, otherwise the OPCT payload length.</returns>
    /// <exception cref="ArgumentException">The requested key is incompatible with the file options.</exception>
    internal static int GetEncodedLength(in Jpeg2000FileHeaderWrapper wrapper, ReadOnlySpan<Jpeg2000ComponentPlane> planes, bool reversible, CancellationToken token)
    {
        var key = wrapper.Options.ChromaKey.Span;
        if (key.IsEmpty)
        {
            return 0;
        }

        const string KeyName = nameof(Jpeg2000FileOptions.ChromaKey);
        if (!wrapper.Jpx || !reversible || wrapper.Options.Opacity != Jpeg2000AlphaAssociation.None)
        {
            throw new ArgumentException("A colour key requires reversible JPX encoding without an opacity plane.", KeyName);
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(key.Length, planes.Length, KeyName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, byte.MaxValue, KeyName);
        var length = PrefixBytes;
        for (var index = 0; index < key.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var precision = planes[index].Precision;
            var limit = 1L << (precision.Bits - (precision.Signed ? 1 : 0));
            ArgumentOutOfRangeException.ThrowIfLessThan(key[index], precision.Signed ? -limit : 0, KeyName);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(key[index], limit, KeyName);
            length += EncodedValueBytes(precision.Bits);
        }

        return length;
    }

    /// <summary>Writes an OPCT payload using the validated component precisions and sign extension.</summary>
    /// <param name="key">One native sample per colour channel.</param>
    /// <param name="planes">The source component precisions.</param>
    /// <param name="destination">The exact OPCT payload storage.</param>
    internal static void Write(ReadOnlySpan<long> key, ReadOnlySpan<Jpeg2000ComponentPlane> planes, Span<byte> destination)
    {
        destination[0] = OpacityType;
        destination[1] = (byte)key.Length;
        destination = destination[PrefixBytes..];
        for (var index = 0; index < key.Length; index++)
        {
            var bytes = EncodedValueBytes(planes[index].Precision.Bits);
            var value = key[index];
            for (var remaining = bytes; remaining > 0; remaining--)
            {
                destination[remaining - 1] = unchecked((byte)value);
                value >>= Jpeg2000SamplePrecision.ByteBits;
            }

            destination = destination[bytes..];
        }
    }

    /// <summary>Resolves the sample range after nonlinear transformation or palette lookup.</summary>
    /// <param name="metadata">The file's channel mappings.</param>
    /// <param name="precisions">The decoded component ranges, or empty when SIZ is sufficient.</param>
    /// <param name="channel">The logical channel number.</param>
    /// <returns>The range used for the key value.</returns>
    private static Jpeg2000SamplePrecision GetKeyPrecision(scoped in Jpeg2000FileMetadata metadata, ReadOnlySpan<Jpeg2000SamplePrecision> precisions, int channel)
    {
        var mapping = metadata.GetChannelMapping(channel);
        if (!mapping.IsDirect)
        {
            return metadata.GetPalettePrecision(mapping.Column);
        }

        return precisions.IsEmpty ? Jpeg2000Header.GetComponentPrecision(metadata.Codestream, mapping.Component) : precisions[mapping.Component];
    }

    /// <summary>Reads a big-endian key value and verifies its sign extension.</summary>
    /// <param name="source">Advances past the value.</param>
    /// <param name="precision">The associated logical channel's precision.</param>
    /// <returns>One unsigned or two's-complement value.</returns>
    /// <exception cref="InvalidDataException">The sample bytes or sign padding are invalid.</exception>
    private static long ReadValue(ref ReadOnlySpan<byte> source, Jpeg2000SamplePrecision precision)
    {
        var bits = precision.Bits;
        var bytes = EncodedValueBytes(bits);
        if (bytes > source.Length)
        {
            throw new InvalidDataException("A JPX chroma-key value is truncated.");
        }

        var value = 0L;
        foreach (var next in source[..bytes])
        {
            value = (value << Jpeg2000SamplePrecision.ByteBits) | next;
        }

        source = source[bytes..];
        var mask = (1L << bits) - 1;
        var sign = precision.Signed ? 1L << (bits - 1) : 0;
        var normalized = ((value & mask) ^ sign) - sign;
        var wireMask = (1L << (bytes * Jpeg2000SamplePrecision.ByteBits)) - 1;
        return (normalized & wireMask) == value
            ? normalized
            : throw new InvalidDataException("A JPX chroma-key value uses invalid sign padding.");
    }

    /// <summary>Gets the number of complete bytes carrying one key sample.</summary>
    /// <param name="bits">The component's declared sample precision.</param>
    /// <returns>The number of bytes including any sign padding.</returns>
    private static int EncodedValueBytes(int bits) => ((bits - 1) / Jpeg2000SamplePrecision.ByteBits) + 1;
}
