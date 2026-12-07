// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Mp4;

namespace HyperCodecs.Mjpeg;

/// <summary>Packages independent JPEG 2000 codestreams as Motion JPEG 2000 video samples.</summary>
public static class MotionJpeg2000
{
    /// <summary>The end-of-codestream marker of JPEG 2000.</summary>
    private const ushort EndOfCodestream = 0xFFD9;

    /// <summary>Writes a sample with one JPEG 2000 picture or two fields in storage order.</summary>
    /// <param name="first">The complete raw codestream for the picture or the first stored field.</param>
    /// <param name="second">The complete raw codestream for the second stored field, or empty for a progressive picture.</param>
    /// <param name="destination">Receives the codestream boxes. Its writable memory must not overlap either input.</param>
    /// <param name="cancellationToken">Cancels writing before the sample is committed.</param>
    /// <exception cref="InvalidDataException">An input lacks the start or end marker of a raw codestream.</exception>
    /// <exception cref="ArgumentException">The destination overlaps an input codestream.</exception>
    /// <remarks>The container sample description needs the <c>mjp2</c> codec tag, JP2 header and the field order when fields are present.</remarks>
    public static void WriteSample(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        Validate(first);
        if (!second.IsEmpty)
        {
            Validate(second);
        }

        var firstLength = checked(Mp4Boxes.HeaderSize + first.Length);
        var sampleLength = second.IsEmpty ? firstLength : checked(firstLength + Mp4Boxes.HeaderSize + second.Length);
        var target = destination.GetSpan(sampleLength)[..sampleLength];
        if (target.Overlaps(first) || target.Overlaps(second))
        {
            throw new ArgumentException("The Motion JPEG 2000 output must not overwrite its input.", nameof(destination));
        }

        WriteBox(first, target[..firstLength]);
        if (!second.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteBox(second, target[firstLength..]);
        }

        destination.Advance(sampleLength);
    }

    /// <summary>Checks raw JPEG 2000 framing.</summary>
    /// <param name="source">A candidate codestream.</param>
    /// <exception cref="InvalidDataException">The codestream lacks a start or end marker.</exception>
    private static void Validate(ReadOnlySpan<byte> source)
    {
        if (source.Length < sizeof(uint) || !MotionJpeg2000Sample.IsCodestream(source) || BinaryPrimitives.ReadUInt16BigEndian(source[^sizeof(ushort)..]) != EndOfCodestream)
        {
            throw new InvalidDataException("Motion JPEG 2000 writing requires a complete raw codestream.");
        }
    }

    /// <summary>Writes one JPEG 2000 contiguous codestream box.</summary>
    /// <param name="source">The codestream payload.</param>
    /// <param name="target">The exact output span for this box.</param>
    private static void WriteBox(ReadOnlySpan<byte> source, Span<byte> target)
    {
        BinaryPrimitives.WriteInt32BigEndian(target, target.Length);
        "jp2c"u8.CopyTo(target[sizeof(uint)..]);
        source.CopyTo(target[Mp4Boxes.HeaderSize..]);
    }
}
