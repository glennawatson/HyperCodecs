// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Writes test JPX wrappers with box data stored outside their presentation headers.</summary>
internal static class JpxReferenceInput
{
    /// <summary>The displayed palette sample when the file uses mapped opacity.</summary>
    internal const byte PaletteSample = 64;

    /// <summary>The offset, length and resource index of a fragment.</summary>
    private const int FragmentBytes = sizeof(ulong) + sizeof(uint) + sizeof(ushort);

    /// <summary>The fragment count plus a pair of range entries.</summary>
    private const int PairBytes = sizeof(ushort) + FragmentBytes + FragmentBytes;

    /// <summary>Builds a file with a referenced colour group and optional referenced palette and opacity.</summary>
    /// <param name="raw">The grayscale codestream, optionally with one following opacity plane.</param>
    /// <param name="scattered">Whether multi-byte presentation payloads cross media boxes.</param>
    /// <param name="mappedOpacity">Whether to map the first component through a one-entry palette.</param>
    /// <returns>The test JPX file.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> raw, bool scattered, bool mappedOpacity) =>
        Wrap(raw, scattered, mappedOpacity, fragmentedCodestream: false, implicitOpacity: false);

    /// <summary>Builds a file with independent fragmentation of presentation data and the codestream.</summary>
    /// <param name="raw">The grayscale codestream, optionally with one following opacity plane.</param>
    /// <param name="scattered">Whether multi-byte presentation payloads cross media boxes.</param>
    /// <param name="mappedOpacity">Whether to map the first component through a one-entry palette.</param>
    /// <param name="fragmentedCodestream">Whether the codestream also crosses media boxes.</param>
    /// <param name="implicitOpacity">Whether OPCT rather than CDEF identifies the final opacity component.</param>
    /// <returns>The test JPX file.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> raw, bool scattered, bool mappedOpacity, bool fragmentedCodestream, bool implicitOpacity) =>
        Wrap(raw, scattered, mappedOpacity, fragmentedCodestream, implicitOpacity, mappedOpacity ? new(1, 1, 1, 1, 0, 0) : null);

    /// <summary>Writes a gray JPX whose registered geometry is stored in a referenced box.</summary>
    /// <param name="raw">The independently encoded grayscale codestream.</param>
    /// <param name="registration">The layer grid and placement.</param>
    /// <param name="scattered">Whether to split both metadata and codestream boxes.</param>
    /// <returns>The test JPX file.</returns>
    internal static byte[] WrapRegistered(ReadOnlySpan<byte> raw, Jpeg2000LayerRegistration registration, bool scattered) =>
        Wrap(raw, scattered, mappedOpacity: false, fragmentedCodestream: scattered, implicitOpacity: false, registration);

    /// <summary>Writes a gray JPX whose registration box is referenced with an arbitrary payload.</summary>
    /// <param name="raw">The independently encoded grayscale codestream.</param>
    /// <param name="payload">The referenced registration bytes.</param>
    /// <param name="scattered">Whether to separate the payload into two media boxes.</param>
    /// <returns>The test JPX file.</returns>
    internal static byte[] WrapRegistrationPayload(ReadOnlySpan<byte> raw, ReadOnlySpan<byte> payload, bool scattered)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 1, .. "jpx "u8]);
        WriteBox(output, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        var layer = new ArrayBufferWriter<byte>();
        WriteBox(layer, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);
        WriteReference(output, layer, "creg"u8, payload, scattered);
        WriteBox(output, "jplh"u8, layer.WrittenSpan);
        WriteBox(output, "jp2c"u8, raw);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Writes referenced presentation metadata followed by the codestream.</summary>
    /// <param name="raw">The native codestream.</param>
    /// <param name="scattered">Whether presentation references use separate media boxes.</param>
    /// <param name="mappedOpacity">Whether the first component uses a palette and a separate alpha channel.</param>
    /// <param name="fragmentedCodestream">Whether the codestream uses separate media boxes.</param>
    /// <param name="implicitOpacity">Whether opacity is declared by OPCT rather than CDEF.</param>
    /// <param name="registration">The optional single-codestream grid.</param>
    /// <returns>The test JPX file.</returns>
    private static byte[] Wrap(ReadOnlySpan<byte> raw, bool scattered, bool mappedOpacity, bool fragmentedCodestream, bool implicitOpacity, Jpeg2000LayerRegistration? registration)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 1, .. "jpx "u8]);
        WriteBox(output, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        var layer = new ArrayBufferWriter<byte>();
        var color = new ArrayBufferWriter<byte>();
        WriteBox(color, "colr"u8, [1, 0, 1, 0, 0, 0, (byte)Jpeg2000ColorSpace.Grayscale]);
        WriteReference(output, layer, "cgrp"u8, color.WrittenSpan, scattered);
        if (mappedOpacity)
        {
            WriteMappedOpacity(output, layer, scattered, implicitOpacity);
        }

        if (registration is { } placement)
        {
            WriteRegistration(output, layer, placement, scattered);
        }

        WriteBox(output, "jplh"u8, layer.WrittenSpan);
        if (fragmentedCodestream)
        {
            var fragments = new ArrayBufferWriter<byte>();
            WriteFragmentList(output, fragments, raw, scattered: true);
            WriteBox(output, "ftbl"u8, fragments.WrittenSpan);
        }
        else
        {
            WriteBox(output, "jp2c"u8, raw);
        }

        return output.WrittenSpan.ToArray();
    }

    /// <summary>Stores palette and mapping in JPCH and a component definition in JPLH.</summary>
    /// <param name="output">The complete file with media bytes already written.</param>
    /// <param name="layer">The accumulating layer header.</param>
    /// <param name="scattered">Whether references use nonadjacent ranges.</param>
    /// <param name="implicitOpacity">Whether the layer declares opacity without listing channels.</param>
    private static void WriteMappedOpacity(ArrayBufferWriter<byte> output, ArrayBufferWriter<byte> layer, bool scattered, bool implicitOpacity)
    {
        var codestream = new ArrayBufferWriter<byte>();
        WriteReference(output, codestream, "pclr"u8, [0, 1, 1, Jpeg2000SamplePrecision.ByteBits - 1, PaletteSample], scattered);
        WriteReference(output, codestream, "cmap"u8, [0, 0, 1, 0, 0, 1, 0, 0], scattered);
        WriteBox(output, "jpch"u8, codestream.WrittenSpan);
        if (implicitOpacity)
        {
            WriteReference(output, layer, "opct"u8, [0], scattered: false);
        }
        else
        {
            WriteReference(output, layer, "cdef"u8, [0, 0x02, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0, 0], scattered);
        }
    }

    /// <summary>Writes a reference to an independently serialized single-codestream CREG payload.</summary>
    /// <param name="output">The file containing the target media ranges.</param>
    /// <param name="layer">The layer header containing the cross-reference.</param>
    /// <param name="registration">The scale numerators, denominators and offsets.</param>
    /// <param name="scattered">Whether to separate the registration fragments.</param>
    private static void WriteRegistration(ArrayBufferWriter<byte> output, ArrayBufferWriter<byte> layer, Jpeg2000LayerRegistration registration, bool scattered)
    {
        Span<byte> payload = [0, 0, 0, 0, 0, 0, registration.StepX, registration.StepY, registration.OffsetX, registration.OffsetY];
        BinaryPrimitives.WriteUInt16BigEndian(payload, registration.GridX);
        BinaryPrimitives.WriteUInt16BigEndian(payload[sizeof(ushort)..], registration.GridY);
        WriteReference(output, layer, "creg"u8, payload, scattered);
    }

    /// <summary>Copies the box data to one or two media payloads and writes offsets to those bytes.</summary>
    /// <param name="output">The file receiving the media data.</param>
    /// <param name="header">The box containing the reference.</param>
    /// <param name="type">The referenced box type.</param>
    /// <param name="payload">The box data without a physical box header.</param>
    /// <param name="scattered">Whether the fragments are separated by a box header.</param>
    private static void WriteReference(ArrayBufferWriter<byte> output, ArrayBufferWriter<byte> header, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload, bool scattered)
    {
        var reference = new ArrayBufferWriter<byte>();
        reference.Write(type);
        WriteFragmentList(output, reference, payload, scattered);
        WriteBox(header, "cref"u8, reference.WrittenSpan);
    }

    /// <summary>Writes a fragment list pointing to payload ranges in the output file.</summary>
    /// <param name="output">The file receiving the media data.</param>
    /// <param name="target">The box receiving the fragment list.</param>
    /// <param name="payload">The bytes referenced by the fragment list.</param>
    /// <param name="scattered">Whether the fragments are separated by a box header.</param>
    private static void WriteFragmentList(ArrayBufferWriter<byte> output, ArrayBufferWriter<byte> target, ReadOnlySpan<byte> payload, bool scattered)
    {
        var split = payload.Length / sizeof(ushort);
        var firstOffset = output.WrittenCount + Jp2Boxes.HeaderSize;
        WriteBox(output, "mdat"u8, scattered ? payload[..split] : payload);
        var secondOffset = firstOffset + split;
        if (scattered)
        {
            secondOffset = output.WrittenCount + Jp2Boxes.HeaderSize;
            WriteBox(output, "mdat"u8, payload[split..]);
        }

        Span<byte> list = stackalloc byte[PairBytes];
        list.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(list, sizeof(ushort));
        WriteFragment(list[sizeof(ushort)..], firstOffset, split);
        WriteFragment(list[(sizeof(ushort) + FragmentBytes)..], secondOffset, payload.Length - split);
        WriteBox(target, "flst"u8, list);
    }

    /// <summary>Writes a local range into a fragment entry.</summary>
    /// <param name="entry">The zeroed entry.</param>
    /// <param name="offset">The absolute file offset.</param>
    /// <param name="length">The range length.</param>
    private static void WriteFragment(Span<byte> entry, int offset, int length)
    {
        BinaryPrimitives.WriteUInt64BigEndian(entry, (ulong)offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[sizeof(ulong)..], (uint)length);
    }

    /// <summary>Appends a bounded short ISO box.</summary>
    /// <param name="output">The accumulating data.</param>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The contents after the box header.</param>
    private static void WriteBox(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        var length = Jp2Boxes.HeaderSize + payload.Length;
        var bytes = output.GetSpan(length);
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)length);
        type.CopyTo(bytes[sizeof(uint)..]);
        payload.CopyTo(bytes[Jp2Boxes.HeaderSize..]);
        output.Advance(length);
    }
}
