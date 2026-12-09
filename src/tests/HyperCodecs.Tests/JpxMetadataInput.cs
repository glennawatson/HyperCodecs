// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Builds original JPX header combinations around small controlled codestreams.</summary>
internal static class JpxMetadataInput
{
    /// <summary>Gets a two-row palette containing signed 38-bit and unsigned 16-bit samples.</summary>
    internal static ReadOnlySpan<byte> WidePalette =>
    [
        0x00, 0x02, 0x02, 0xA5, 0x0F,
        0x3F, 0xFF, 0xFF, 0xFF, 0xFE, 0x12, 0x34,
        0x1F, 0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x01,
    ];

    /// <summary>Gets a map with two palette columns and one direct channel sourced from the original component.</summary>
    internal static ReadOnlySpan<byte> MixedMapping => [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 0, 0];

    /// <summary>Creates a zero-origin one-pixel codestream from the supplied precision descriptors.</summary>
    /// <param name="precisions">One native descriptor per channel.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The source codestream.</returns>
    internal static byte[] Codestream(ReadOnlySpan<Jpeg2000SamplePrecision> precisions, CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        Span<Jpeg2000ComponentPlane> planeStorage = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        Span<int> sampleStorage = stackalloc int[Jpeg2000Header.MaximumNativeComponents];
        var planes = planeStorage[..precisions.Length];
        var samples = sampleStorage[..precisions.Length];
        for (var index = 0; index < planes.Length; index++)
        {
            planes[index] = new(size, index, 0, 0, 1, 1, precisions[index]);
            samples[index] = precisions[index].Signed ? 0 : precisions[index].Midpoint;
        }

        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, Jpeg2000EncodingOptions.Default, output, token);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Wraps a codestream with independently authored JPX header scopes.</summary>
    /// <param name="codestream">The raw codestream.</param>
    /// <param name="defaults">The optional JP2H payload.</param>
    /// <param name="component">The optional JPCH payload.</param>
    /// <param name="layer">The optional JPLH payload.</param>
    /// <returns>A single-codestream JPX file.</returns>
    internal static byte[] Wrap(ReadOnlySpan<byte> codestream, ReadOnlySpan<byte> defaults, ReadOnlySpan<byte> component, ReadOnlySpan<byte> layer)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write(Jpeg2000Image.Jp2Signature);
        Jp2OpacityInput.WriteBox(output, "ftyp"u8, [.. "jpx "u8, 0, 0, 0, 0, .. "jpx "u8]);
        Jp2OpacityInput.WriteBox(output, "rreq"u8, [1, 0, 0, 0, 0, 0, 0]);
        WriteOptional(output, "jp2h"u8, defaults);
        WriteOptional(output, "jpch"u8, component);
        WriteOptional(output, "jplh"u8, layer);
        Jp2OpacityInput.WriteBox(output, "jp2c"u8, codestream);
        return output.WrittenSpan.ToArray();
    }

    /// <summary>Wraps an existing codestream with one supplied JPX layer opacity payload.</summary>
    /// <param name="codestream">The raw codestream.</param>
    /// <param name="opacity">The complete OPCT box payload.</param>
    /// <returns>A single-codestream JPX file.</returns>
    internal static byte[] WrapOpacity(ReadOnlySpan<byte> codestream, ReadOnlySpan<byte> opacity)
    {
        var header = new ArrayBufferWriter<byte>();
        Jp2OpacityInput.WriteBox(header, "opct"u8, opacity);
        return Wrap(codestream, [], [], header.WrittenSpan);
    }

    /// <summary>Writes an optional test superbox only when it has a payload.</summary>
    /// <param name="output">The output box sequence.</param>
    /// <param name="type">The four type bytes.</param>
    /// <param name="data">The optional payload.</param>
    private static void WriteOptional(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        if (!data.IsEmpty)
        {
            Jp2OpacityInput.WriteBox(output, type, data);
        }
    }
}
