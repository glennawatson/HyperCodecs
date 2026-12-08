// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Video;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Converts decoded JPEG components to packed RGBA output.</summary>
internal static class JpegPixels
{
    /// <summary>Size of an opaque RGBA pixel with the alpha channel set.</summary>
    private const uint Opaque = 0xFF000000;

    /// <summary>The position of green in the packed output.</summary>
    private const int GreenShift = 8;

    /// <summary>The position of blue in the packed output.</summary>
    private const int BlueShift = 16;

    /// <summary>The offset used when extracting the blue component.</summary>
    private const uint ChannelMask = byte.MaxValue;

    /// <summary>Selects the low byte of each of the four little-endian pixels.</summary>
    private static readonly Vector128<byte> PlaneShuffle = Vector128.Create(0xFFFFFFFF0C080400UL, ulong.MaxValue).AsByte();

    /// <summary>The RGB weights in the order needed to reuse the BGRA kernels.</summary>
    private static readonly ColorMatrix RedGreenBlueAlphaMatrix = Reorder(ColorMatrix.Bt601Full);

    /// <summary>Writes all the pixels using the component colour encoding declared by the JPEG.</summary>
    /// <param name="samples">The decoded component planes.</param>
    /// <param name="output">The packed RGBA buffer.</param>
    /// <param name="header">The dimensions and colour encoding.</param>
    /// <param name="cancellationToken">Cancels the conversion.</param>
    internal static void Convert(ReadOnlySpan<byte> samples, Span<byte> output, in JpegHeader header, CancellationToken cancellationToken)
    {
        var planeLength = header.Size.Width * header.Size.Height;
        for (var y = 0; y < header.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = y * header.Size.Width;
            var row = output.Slice(offset * ImageSize.PixelBytes, header.Size.Width * ImageSize.PixelBytes);
            ConvertRow(new(samples, planeLength, offset, header.Size.Width), row, header.Color);
        }
    }

    /// <summary>Transforms the first three JPEG planes in place and preserves the fourth plane.</summary>
    /// <param name="samples">The reconstructed full-resolution component planes.</param>
    /// <param name="size">The common sample dimensions.</param>
    /// <param name="cyanMagentaYellowBlack">Whether to complement RGB to CMY (Adobe Technical Note 5116, 13.1).</param>
    /// <param name="cancellationToken">Cancels conversion between rows.</param>
    internal static void TransformPdfPlanes(Span<byte> samples, ImageSize size, bool cyanMagentaYellowBlack, CancellationToken cancellationToken)
    {
        const uint CyanMagentaYellowInvert = 0x00FFFFFF;
        var complement = cyanMagentaYellowBlack ? CyanMagentaYellowInvert : 0;
        var length = size.Width * size.Height;
        for (var offset = 0; offset < length; offset += size.Width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = samples.Slice(offset, size.Width);
            var second = samples.Slice(length + offset, size.Width);
            var third = samples.Slice(length + length + offset, size.Width);
            TransformPdfRow(first, second, third, complement);
        }
    }

    /// <summary>Replaces one row of YCbCr with RGB or CMY without extra sample storage.</summary>
    /// <param name="first">The luma row, replaced with red or cyan.</param>
    /// <param name="second">The Cb row, replaced with green or magenta.</param>
    /// <param name="third">The Cr row, replaced with blue or yellow.</param>
    /// <param name="complement">The mask for the colour samples to complement.</param>
    private static void TransformPdfRow(Span<byte> first, Span<byte> second, Span<byte> third, uint complement)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            var weights = LumaChromaWeights128.From(RedGreenBlueAlphaMatrix);
            var mask = Vector128.Create((int)complement);
            for (; x <= first.Length - Vector128<int>.Count; x += Vector128<int>.Count)
            {
                var redGreenBlueAlpha = weights.Pixels(LoadFour(first[x..]), LoadFour(third[x..]), LoadFour(second[x..])) ^ mask;
                StorePlaneSamples(first[x..], redGreenBlueAlpha);
                StorePlaneSamples(second[x..], Vector128.ShiftRightLogical(redGreenBlueAlpha, GreenShift));
                StorePlaneSamples(third[x..], Vector128.ShiftRightLogical(redGreenBlueAlpha, BlueShift));
            }
        }

        for (; x < first.Length; x++)
        {
            var redGreenBlueAlpha = LumaChroma(first[x], second[x], third[x]) ^ complement;
            first[x] = (byte)redGreenBlueAlpha;
            second[x] = (byte)(redGreenBlueAlpha >> GreenShift);
            third[x] = (byte)(redGreenBlueAlpha >> BlueShift);
        }
    }

    /// <summary>Stores four plane bytes from the low byte of each packed pixel.</summary>
    /// <param name="destination">The output row at the first affected sample.</param>
    /// <param name="pixels">The four pixel values.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void StorePlaneSamples(Span<byte> destination, Vector128<int> pixels) =>
        BinaryPrimitives.WriteUInt32LittleEndian(destination, Vector128.Shuffle(pixels.AsByte(), PlaneShuffle).AsUInt32().ToScalar());

    /// <summary>Processes a row using vectors for the common luma and chroma layout.</summary>
    /// <param name="samples">The component samples in the row.</param>
    /// <param name="output">The row output.</param>
    /// <param name="color">The colour interpretation.</param>
    private static void ConvertRow(in JpegSampleRows samples, Span<byte> output, JpegColor color)
    {
        var x = 0;
        if (color == JpegColor.LumaChroma && Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            var weights = LumaChromaWeights128.From(RedGreenBlueAlphaMatrix);
            ref var pixels = ref MemoryMarshal.GetReference(MemoryMarshal.Cast<byte, int>(output));
            for (; x <= samples.First.Length - Vector128<int>.Count; x += Vector128<int>.Count)
            {
                var result = weights.Pixels(LoadFour(samples.First[x..]), LoadFour(samples.Third[x..]), LoadFour(samples.Second[x..]));
                result.StoreUnsafe(ref pixels, (nuint)x);
            }
        }

        for (; x < samples.First.Length; x++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output[(x * ImageSize.PixelBytes)..], Pixel(samples, x, color));
        }
    }

    /// <summary>Loads four adjacent channels into four integer lanes.</summary>
    /// <param name="source">The first channel value and the samples after it.</param>
    /// <returns>The first four samples widened to integers.</returns>
    private static Vector128<int> LoadFour(ReadOnlySpan<byte> source)
    {
        var bytes = Vector128.CreateScalar(BinaryPrimitives.ReadUInt32LittleEndian(source)).AsByte();
        return Vector128.WidenLower(Vector128.WidenLower(bytes)).AsInt32();
    }

    /// <summary>Converts one pixel using integer channel arithmetic.</summary>
    /// <param name="samples">The component samples in the row.</param>
    /// <param name="x">The pixel index.</param>
    /// <param name="color">The colour interpretation.</param>
    /// <returns>The packed RGBA pixel.</returns>
    private static uint Pixel(in JpegSampleRows samples, int x, JpegColor color)
    {
        var first = samples.First[x];
        return color switch
        {
            JpegColor.Gray => Pack(first, first, first),
            JpegColor.WhiteIsZero => GrayFromWhite(first),
            JpegColor.RedGreenBlue => Pack(first, samples.Second[x], samples.Third[x]),
            JpegColor.LumaChroma => LumaChroma(first, samples.Second[x], samples.Third[x]),
            JpegColor.LumaChromaBlack => ApplyBlack(~LumaChroma(first, samples.Second[x], samples.Third[x]), samples.Fourth[x]),
            JpegColor.AdobeCyanMagentaYellowBlack => ApplyBlack(Pack(first, samples.Second[x], samples.Third[x]), samples.Fourth[x]),
            _ => ApplyBlack(~Pack(first, samples.Second[x], samples.Third[x]), byte.MaxValue - samples.Fourth[x]),
        };
    }

    /// <summary>Converts one white-is-zero gray level without inverting its alpha channel.</summary>
    /// <param name="sample">The original gray sample.</param>
    /// <returns>The opaque gray RGBA pixel in packed byte order.</returns>
    private static uint GrayFromWhite(byte sample)
    {
        var dark = (uint)(byte.MaxValue - sample);
        return Pack(dark, dark, dark);
    }

    /// <summary>Applies the full-range JFIF luma and chroma conversion.</summary>
    /// <param name="y">The luma value.</param>
    /// <param name="chromaBlue">The blue difference value.</param>
    /// <param name="chromaRed">The red difference value.</param>
    /// <returns>The packed RGBA pixel.</returns>
    private static uint LumaChroma(int y, int chromaBlue, int chromaRed) => (uint)LumaChromaConverter.Pixel(y, chromaRed, chromaBlue, RedGreenBlueAlphaMatrix);

    /// <summary>Applies the inverse black sample to the inverted CMY values.</summary>
    /// <param name="cyanMagentaYellow">The inverted cyan, magenta and yellow samples.</param>
    /// <param name="inverseBlack">The inverted black sample.</param>
    /// <returns>The packed RGB approximation with opaque alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ApplyBlack(uint cyanMagentaYellow, int inverseBlack) =>
        Pack(
            Multiply(cyanMagentaYellow & ChannelMask, inverseBlack),
            Multiply((cyanMagentaYellow >> GreenShift) & ChannelMask, inverseBlack),
            Multiply((cyanMagentaYellow >> BlueShift) & ChannelMask, inverseBlack));

    /// <summary>Multiplies two byte channels with rounding.</summary>
    /// <param name="channel">The colour component.</param>
    /// <param name="white">The inverse black component.</param>
    /// <returns>The resulting channel.</returns>
    private static uint Multiply(uint channel, int white) => ((channel * (uint)white) + (byte.MaxValue >> 1)) / byte.MaxValue;

    /// <summary>Packs three channels in little-endian RGBA order.</summary>
    /// <param name="red">The red component.</param>
    /// <param name="green">The green component.</param>
    /// <param name="blue">The blue component.</param>
    /// <returns>The packed colour.</returns>
    private static uint Pack(uint red, uint green, uint blue) => Opaque | red | (green << GreenShift) | (blue << BlueShift);

    /// <summary>Swaps chroma meanings so the existing kernels emit RGBA instead of BGRA.</summary>
    /// <param name="matrix">The normal RGB weights.</param>
    /// <returns>The weights to use with reversed chroma input.</returns>
    private static ColorMatrix Reorder(in ColorMatrix matrix) =>
        new(matrix.LumaOffset, matrix.LumaScale, matrix.BlueFromChromaBlue, matrix.GreenFromChromaRed, matrix.GreenFromChromaBlue, matrix.RedFromChromaRed);
}
