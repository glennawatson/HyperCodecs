// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Mjpeg;
using static HyperCodecs.Tests.JpegSamplingTests;

namespace HyperCodecs.Tests;

/// <summary>Checks T.81 restart framing, predictor resets and compatibility with JPEG over RTP.</summary>
public sealed class JpegRestartEncoderTests
{
    /// <summary>The quality used by the restart cases.</summary>
    private const int Quality = 90;

    /// <summary>The seed for repeatable nonuniform pixels.</summary>
    private const int PixelSeed = 0x2435;

    /// <summary>The mask for the repeating RST0 through RST7 sequence.</summary>
    private const int RestartMask = JpegMarker.DefineRestart7 - JpegMarker.DefineRestart0;

    /// <summary>The packed stride of RGB24 input.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>Checks marker count and decoded equality with all writer entry points.</summary>
    /// <param name="profile">The input layout and sampling.</param>
    /// <param name="interval">The restart interval in minimum coded units.</param>
    /// <param name="units">The total number of coded units for the odd image size.</param>
    /// <param name="cancellationToken">Cancels JPEG processing.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    [Arguments("gray", 1, 60)]
    [Arguments("gray", 60, 60)]
    [Arguments("gray", (int)ushort.MaxValue, 60)]
    [Arguments("rgbx", 0, 60)]
    [Arguments("rgbx", 3, 60)]
    [Arguments("rgb24", 2, 30)]
    [Arguments("bgra", 3, 15)]
    [Arguments("cmyk", 1, 60)]
    [Arguments("ycck", 2, 15)]
    public async Task Encode_RestartIntervals_PreserveDecodedPixels(string profile, int interval, int units, CancellationToken cancellationToken)
    {
        const int Width = 75;
        const int Height = 41;
        ImageSize size = new(Width, Height);
        var pixels = RandomPixels(size, profile);
        var uninterrupted = new ArrayBufferWriter<byte>();
        var restarted = new ArrayBufferWriter<byte>();
        Encode(profile, pixels, size, new(Quality, 0), uninterrupted, cancellationToken);
        Encode(profile, pixels, size, new(Quality, interval), restarted, cancellationToken);

        var declared = GetSegment(restarted.WrittenSpan, JpegMarker.DefineRestartInterval);
        var intervalMatches = interval == 0 ? declared.IsEmpty : JpegHeader.ReadRestartInterval(declared) == interval;
        var expected = interval == 0 ? 0 : (units - 1) / interval;
        var markerSequence = MatchesMarkers(GetScan(restarted.WrittenSpan), expected);
        var expectedPixels = new byte[size.RedGreenBlueAlphaByteCount];
        var actualPixels = new byte[expectedPixels.Length];
        _ = ImageDecoders.Decode(uninterrupted.WrittenMemory, expectedPixels, cancellationToken);
        var actualSize = ImageDecoders.Decode(restarted.WrittenMemory, actualPixels, cancellationToken);

        await Assert.That(intervalMatches).IsTrue();
        await Assert.That(markerSequence).IsTrue();
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(actualPixels.AsSpan().SequenceEqual(expectedPixels)).IsTrue();
    }

    /// <summary>Checks that invalid interval values leave a caller's writer untouched.</summary>
    /// <param name="interval">An interval outside the unsigned 16-bit DRI range.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(ushort.MaxValue + 1)]
    public async Task Encode_InvalidRestartInterval_LeavesWriterUntouched(int interval, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => JpegEncoder.EncodeGray([0], new(1, 1), new JpegEncodingOptions(Quality, interval), output, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Feeds a real encoded scan into RFC 2435 packetization with restart headers.</summary>
    /// <param name="cancellationToken">Cancels encoding and packetizing.</param>
    /// <returns>A task representing the checks.</returns>
    [Test]
    public async Task Encode422_RestartScan_CanBePacketized(CancellationToken cancellationToken)
    {
        const int HeaderBytes = 8;
        const int TypeOffset = 4;
        const byte RestartType = 64;
        const ushort Interval = 3;
        const int Width = 64;
        const int Height = 32;
        ImageSize size = new(Width, Height);
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(RandomPixels(size, "rgbx"), size, new JpegEncodingOptions(Quality, Interval), JpegChromaSubsampling.Yuv422, output, cancellationToken);
        var scan = GetScan(output.WrittenSpan);
        var defineQuantizationTable = GetSegment(output.WrittenSpan, JpegMarker.DefineQuantisationTable);
        Span<byte> tables = stackalloc byte[JpegEncoderTables.QuantisationLength];
        defineQuantizationTable.Slice(1, JpegDiscreteCosineTransformOrder.Coefficients).CopyTo(tables);
        defineQuantizationTable[(JpegDiscreteCosineTransformOrder.Coefficients + sizeof(ushort))..].CopyTo(tables[JpegDiscreteCosineTransformOrder.Coefficients..]);
        var format = new JpegRtpFrameFormat(size.Width, size.Height, JpegRtpSampling.Yuv422, Interval);
        var frame = JpegRtpPacketizer.Prepare(scan, tables, format, cancellationToken);
        var payload = new byte[scan.Length + tables.Length + HeaderBytes + sizeof(uint) + sizeof(uint)];
        var packet = JpegRtpPacketizer.WritePayload(frame, 0, payload, cancellationToken);
        ReadOnlySpan<byte> restartHeader = [0x00, (byte)Interval, 0xFF, 0xFF];
        var restart = payload.AsSpan(HeaderBytes, restartHeader.Length).SequenceEqual(restartHeader);
        var scanMatches = payload.AsSpan(packet.PayloadLength - scan.Length, scan.Length).SequenceEqual(scan);
        await Assert.That(packet.IsLast).IsTrue();
        await Assert.That(payload[TypeOffset]).IsEqualTo(RestartType);
        await Assert.That(restart).IsTrue();
        await Assert.That(scanMatches).IsTrue();
    }

    /// <summary>Exercises restart boundaries across arbitrary dimensions and interval lengths.</summary>
    /// <param name="cancellationToken">Cancels generation and encoding.</param>
    [Test]
    public void Encode_GeneratedIntervals_MatchMinimumCodedUnitGrid(CancellationToken cancellationToken)
    {
        const int MaximumEdge = 65;
        const int MaximumInterval = 30;
        const int Cases = 72;
        const string Seed = "0000007mYRGG";
        var inputs = Gen.Select(
            Gen.Int[1, MaximumEdge],
            Gen.Int[1, MaximumEdge],
            Gen.Int[0, MaximumInterval],
            static (width, height, interval) => new RestartCase(new(width, height), interval));
        inputs.Sample(input => CheckGenerated(input, cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Creates deterministic pixels in the requested packed layout.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="profile">The input pixel layout.</param>
    /// <returns>The packed source pixels.</returns>
    internal static byte[] RandomPixels(ImageSize size, string profile)
    {
        var stride = profile switch { "gray" => 1, "rgb24" => RedGreenBlueBytes, _ => ImageSize.PixelBytes };
        var bytes = new byte[size.Width * size.Height * stride];
        new SeededRandom(PixelSeed).NextBytes(bytes);
        return bytes;
    }

    /// <summary>Encodes the selected packed layout at fixed sampling.</summary>
    /// <param name="profile">The input layout and sampling.</param>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The quality and restart interval.</param>
    /// <param name="output">The writer for the encoded JPEG.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void Encode(string profile, ReadOnlySpan<byte> pixels, ImageSize size, JpegEncodingOptions options, IBufferWriter<byte> output, CancellationToken cancellationToken)
    {
        switch (profile)
        {
            case "gray":
                {
                    JpegEncoder.EncodeGray(pixels, size, options, output, cancellationToken);
                    break;
                }

            case "rgb24":
                {
                    JpegEncoder.EncodeRedGreenBlue24(pixels, size, options, JpegChromaSubsampling.Yuv422, output, cancellationToken);
                    break;
                }

            case "bgra":
                {
                    JpegEncoder.EncodeBlueGreenRedAlpha32(pixels, size, options, JpegChromaSubsampling.Yuv420, output, cancellationToken);
                    break;
                }

            case "cmyk":
                {
                    JpegEncoder.EncodeCyanMagentaYellowBlack32(pixels, size, options, output, cancellationToken);
                    break;
                }

            case "ycck":
                {
                    JpegEncoder.EncodeLumaChromaBlack(pixels, size, options, JpegChromaSubsampling.Yuv420, output, cancellationToken);
                    break;
                }

            default:
                {
                    JpegEncoder.Encode(pixels, size, options, JpegChromaSubsampling.Yuv444, output, cancellationToken);
                    break;
                }
        }
    }

    /// <summary>Finds the raw entropy-coded scan following SOS, including its EOI.</summary>
    /// <param name="jpeg">The complete encoded JPEG.</param>
    /// <returns>The scan bytes after the scan header.</returns>
    /// <exception cref="InvalidDataException">The test image has no scan.</exception>
    private static ReadOnlySpan<byte> GetScan(ReadOnlySpan<byte> jpeg)
    {
        var remaining = jpeg[sizeof(ushort)..];
        while (!remaining.IsEmpty)
        {
            var marker = JpegHeader.ReadMarker(ref remaining);
            _ = JpegHeader.ReadSegment(ref remaining);
            if (marker == JpegMarker.StartOfScan)
            {
                return remaining;
            }
        }

        throw new InvalidDataException("Missing JPEG scan.");
    }

    /// <summary>Checks marker order through EOI, distinguishing escaped entropy bytes from actual markers.</summary>
    /// <param name="scan">The scan bytes including EOI.</param>
    /// <param name="expected">The expected number of restart markers.</param>
    /// <returns>Whether the scan has only the correct restart and EOI markers.</returns>
    private static bool MatchesMarkers(ReadOnlySpan<byte> scan, int expected)
    {
        const int MarkerBytes = 2;
        var restarts = 0;
        while (scan.IndexOf(byte.MaxValue) is >= 0 and var offset)
        {
            if (offset == scan.Length - 1)
            {
                return false;
            }

            var marker = (JpegMarker)scan[offset + 1];
            scan = scan[(offset + MarkerBytes)..];
            if (marker == 0)
            {
                continue;
            }

            if (marker == JpegMarker.EndOfImage)
            {
                return scan.IsEmpty && restarts == expected;
            }

            if (marker != JpegMarker.DefineRestart0 + (restarts & RestartMask))
            {
                return false;
            }

            restarts++;
        }

        return false;
    }

    /// <summary>Checks the 4:2:0 unit count and dimensions for one generated input.</summary>
    /// <param name="input">The generated dimensions and restart interval.</param>
    /// <param name="cancellationToken">Cancels processing.</param>
    /// <returns>Whether the scan has the expected restart count and decodes to its declared dimensions.</returns>
    private static bool CheckGenerated(RestartCase input, CancellationToken cancellationToken)
    {
        const int UnitSide = 16;
        var (size, interval) = input;
        var pixels = RandomPixels(size, "rgbx");
        var output = new ArrayBufferWriter<byte>();
        JpegEncoder.Encode(pixels, size, new JpegEncodingOptions(Quality, interval), JpegChromaSubsampling.Yuv420, output, cancellationToken);
        var units = (((size.Width - 1) / UnitSide) + 1) * (((size.Height - 1) / UnitSide) + 1);
        var expected = interval == 0 ? 0 : (units - 1) / interval;
        return MatchesMarkers(GetScan(output.WrittenSpan), expected)
            && ImageDecoders.Decode(output.WrittenMemory, pixels, cancellationToken) == size;
    }

    /// <summary>The dimensions and DRI interval for a generated image.</summary>
    /// <param name="Size">The source dimensions.</param>
    /// <param name="Interval">The restart interval in coded units.</param>
    private readonly record struct RestartCase(ImageSize Size, int Interval);
}
