// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks the extended picture header and Annex D motion code paths.</summary>
public sealed class H263ExtendedPictureTests
{
    /// <summary>The standard sub-QCIF width.</summary>
    private const int Width = 128;

    /// <summary>The standard sub-QCIF height.</summary>
    private const int Height = 96;

    /// <summary>The standard clock divisor that produces 25 pictures per second with a factor of 1000.</summary>
    private const uint ClockDivisor = 72;

    /// <summary>The error for a test stream that cannot be opened.</summary>
    private const string OpenStreamError = "The extended H.263 stream did not open.";

    /// <summary>Checks inherited options, 10-bit time rollover, diagonal rounding and start code prevention.</summary>
    /// <returns>The indexed timing and reconstruction checks.</returns>
    /// <exception cref="InvalidOperationException">The test stream or decoder could not be opened.</exception>
    [Test]
    public async Task Decode_InheritedOptions_UsesExtendedClockAndRounding()
    {
        const int Rollover = 1_023;
        const int AfterDroppedPicture = 2;
        const double Period = 0.04;
        const double DroppedDuration = 0.08;
        const double FinalTime = 0.12;
        var file = new ArrayBufferWriter<byte>();
        WriteClockedPicture(file, Rollover, intra: true, shifted: false);
        WriteClockedPicture(file, 0, intra: false, shifted: true);
        WriteClockedPicture(file, AfterDroppedPicture, intra: false, shifted: false);
        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(OpenStreamError);
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException("No H.263 decoder was selected.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];

        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Duration).IsEqualTo(Period);
        decoder.Decode(packet, frames);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(Period);
        await Assert.That(packet.Duration).IsEqualTo(DroppedDuration);
        decoder.Decode(packet, frames);
        await Assert.That(frames[1].Y.AsSpan(0, Width).SequenceEqual(ExpectedFirstRow(frames[0]))).IsTrue();
        decoder.Reset();
        await Assert.That(() => decoder.Decode(packet, frames)).Throws<InvalidDataException>();

        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(FinalTime);
        await Assert.That(packet.Duration).IsEqualTo(Period);
    }

    /// <summary>Checks all three extended encoder modes through the elementary entry point.</summary>
    /// <param name="mode">The selected encoder mode.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The header and decoded picture checks.</returns>
    /// <exception cref="InvalidOperationException">The encoded stream or decoder could not be opened.</exception>
    [Test]
    [Arguments(H263MotionMode.ExtendedBounded)]
    [Arguments(H263MotionMode.ExtendedLimited)]
    [Arguments(H263MotionMode.ExtendedUnlimited)]
    public async Task Encode_ExtendedModes_RoundTrip(H263MotionMode mode, CancellationToken cancellationToken)
    {
        const int Quantizer = 3;
        const byte FlatSample = 45;
        const byte ChangedSample = 66;
        var encoder = new H263Encoder(Width, Height, Quantizer, mode);
        var encoded = new ArrayBufferWriter<byte>();
        var frame = new VideoFrame(Width, Height, 0);
        frame.Y.AsSpan().Fill(FlatSample);
        frame.U.AsSpan().Fill(FlatSample);
        frame.V.AsSpan().Fill(FlatSample);
        _ = encoder.Encode(frame, forceIntraPicture: false, encoded, cancellationToken);
        _ = encoder.Encode(frame, forceIntraPicture: false, encoded, cancellationToken);
        frame.Y.AsSpan().Fill(ChangedSample);
        _ = encoder.Encode(frame, forceIntraPicture: false, encoded, cancellationToken);

        await using var input = new MemoryStream(encoded.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(OpenStreamError);
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException("No H.263 decoder was selected.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];
        var options = default(H263ExtendedOptions);
        while (container.ReadPacket(packet))
        {
            var header = ReadHeader(packet.Data, options, cancellationToken);
            await Assert.That(header.ExtendedOptions.MotionMode).IsEqualTo(mode);
            await Assert.That(header.Motion.RoundsDown).IsEqualTo(frames.Count == 1);
            options = header.ExtendedOptions;
            decoder.Decode(packet, frames);
        }

        const int ExpectedPictures = 3;
        await Assert.That(frames.Count).IsEqualTo(ExpectedPictures);
        await Assert.That(frames[0].Y.AsSpan().SequenceEqual(frames[1].Y)).IsTrue();
        await Assert.That(frames[2].Y.AsSpan().ContainsAnyExcept(ChangedSample)).IsFalse();
    }

    /// <summary>Checks that custom clock encoding carries both high bits and wraps the ten-bit counter.</summary>
    /// <param name="cancellationToken">Cancels encoding and reading the test sequence.</param>
    /// <returns>The wrapped header time and indexed presentation timestamp checks.</returns>
    /// <exception cref="InvalidOperationException">The encoded stream could not be opened.</exception>
    [Test]
    public async Task Encode_CustomClock_WrapsTenBitCounter(CancellationToken cancellationToken)
    {
        const int Quantizer = 3;
        const int ClockWrap = 1_024;
        const int LastReference = ClockWrap - 1;
        const double Period = 0.04004D;
        const double InsideLastPeriod = 0.02002D;
        var clock = new H263PictureClock((int)ClockDivisor, usesFractionalPeriods: true);
        var encoder = new H263Encoder(Width, Height, Quantizer, H263MotionMode.ExtendedUnlimited, clock);
        var frame = new VideoFrame(Width, Height, 0);
        var file = new ArrayBufferWriter<byte>();
        for (var index = 0; index <= ClockWrap; index++)
        {
            _ = encoder.Encode(frame, forceIntraPicture: index >= LastReference, file, cancellationToken);
        }

        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException(OpenStreamError);
        var packet = new MediaPacket();
        await Assert.That(container.Seek(TimeSpan.FromSeconds((LastReference * Period) + InsideLastPeriod))).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(ReadHeader(packet.Data, default, cancellationToken).TemporalReference).IsEqualTo(LastReference);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(ClockWrap * Period);
        await Assert.That(ReadHeader(packet.Data, default, cancellationToken).TemporalReference).IsEqualTo(0);
    }

    /// <summary>Checks a long Table D.3 code that is legal only in the unlimited range.</summary>
    /// <returns>The decoded vector and range checks.</returns>
    [Test]
    public async Task Decode_ExtendedVector_UsesSignalledRange()
    {
        const int HalfPixelDisplacement = 128;
        const int ReferenceColumn = HalfPixelDisplacement >> 1;
        const byte ReferenceSample = 94;
        var vector = ReadLargeVector();
        var reference = new VideoFrame(Width, Height, 0);
        var destination = new VideoFrame(Width, Height, 0);
        reference.Y[ReferenceColumn] = ReferenceSample;
        H263Motion.Predict(reference, destination, default, vector, new(H263MotionMode.ExtendedUnlimited, false));
        await Assert.That(vector.X).IsEqualTo(HalfPixelDisplacement);
        await Assert.That(destination.Y[0]).IsEqualTo(ReferenceSample);
        await Assert.That(() => H263Motion.Predict(reference, destination, default, vector, new(H263MotionMode.ExtendedLimited, false)))
            .Throws<InvalidDataException>();
    }

    /// <summary>Reads the Table D.3 code for a displacement of 64 luma pixels.</summary>
    /// <returns>The decoded vector.</returns>
    private static H263MotionVector ReadLargeVector()
    {
        const int Capacity = 8;
        const int DifferenceBits = 17;
        const uint DifferenceCode = 0x5554;
        Span<byte> buffer = stackalloc byte[Capacity];
        var writer = new MostSignificantBitWriter(buffer);
        writer.Write(DifferenceCode, DifferenceBits);
        writer.Write(1, 1);
        var reader = new MostSignificantBitReader(buffer[..writer.Complete()]);
        return H263ExtendedMotionCodes.Read(ref reader, default);
    }

    /// <summary>Reads an encoder packet's picture header.</summary>
    /// <param name="data">The coded picture.</param>
    /// <param name="previous">The options it may inherit.</param>
    /// <param name="cancellationToken">Cancels reading supplemental fields.</param>
    /// <returns>The parsed header.</returns>
    private static H263PictureHeader ReadHeader(ReadOnlySpan<byte> data, in H263ExtendedOptions previous, CancellationToken cancellationToken)
    {
        var reader = new MostSignificantBitReader(data);
        return H263PictureHeader.Read(ref reader, previous, cancellationToken);
    }

    /// <summary>Computes the luma prediction independently for the first row of the diagonal test block.</summary>
    /// <param name="reference">The first decoded picture.</param>
    /// <returns>The expected luma row.</returns>
    private static byte[] ExpectedFirstRow(VideoFrame reference)
    {
        const int Divisor = 4;
        var expected = reference.Y.AsSpan(0, Width).ToArray();
        for (var column = 0; column < H263Format.MacroblockSide; column++)
        {
            expected[column] = (byte)((reference.Y[column] + reference.Y[column + 1]
                + reference.Y[Width + column] + reference.Y[Width + column + 1] + 1) / Divisor);
        }

        return expected;
    }

    /// <summary>Writes a 25 Hz picture with a full extended intra header or inherited predictive header.</summary>
    /// <param name="output">The elementary output.</param>
    /// <param name="temporalReference">The ten-bit picture clock.</param>
    /// <param name="intra">Whether to write an intra picture and full options update.</param>
    /// <param name="shifted">Whether the first predicted macroblock uses a diagonal half-pixel vector.</param>
    private static void WriteClockedPicture(ArrayBufferWriter<byte> output, int temporalReference, bool intra, bool shifted)
    {
        const int Capacity = 512;
        const int StartBits = 22;
        const int ByteBits = 8;
        const int FormatBits = 3;
        const uint Prefix = 0x20;
        const uint ExtendedFormat = 7;
        const uint TimingAndMotionFlags = 0x6008;
        const int OptionalFlagBits = 15;
        const int PictureTypeBits = 9;
        const uint ShiftedPictureType = 0b0100_1001;
        const uint PredictedPictureType = 0b0100_0001;
        const int ExtendedTimeBits = 2;
        const int QuantizerBits = 5;
        var writer = new MostSignificantBitWriter(output.GetSpan(Capacity));
        writer.Write(Prefix, StartBits);
        writer.Write((uint)(temporalReference & byte.MaxValue), ByteBits);
        writer.Write(0b10, ExtendedTimeBits);
        writer.Write(0, FormatBits);
        writer.Write(ExtendedFormat, FormatBits);
        writer.Write(intra ? 1U : 0U, FormatBits);
        if (intra)
        {
            writer.Write(1, FormatBits);
            writer.Write(TimingAndMotionFlags, OptionalFlagBits);
        }

        var predictedType = shifted ? ShiftedPictureType : PredictedPictureType;
        writer.Write(intra ? 1U : predictedType, PictureTypeBits);
        writer.Write(0, 1);
        if (intra)
        {
            writer.Write(ClockDivisor, ByteBits);
        }

        writer.Write((uint)(temporalReference >> ByteBits), ExtendedTimeBits);
        if (intra)
        {
            writer.Write(1, 1);
        }

        writer.Write(1, QuantizerBits);
        writer.Write(0, 1);
        WriteMacroblocks(ref writer, intra, shifted);
        output.Advance(writer.Complete());
    }

    /// <summary>Writes intra blocks with distinct coefficients, or one diagonal prediction followed by skips.</summary>
    /// <param name="writer">The writer at the first macroblock.</param>
    /// <param name="intra">Whether to write the independent reference.</param>
    /// <param name="shifted">Whether the first predicted macroblock moves.</param>
    private static void WriteMacroblocks(scoped ref MostSignificantBitWriter writer, bool intra, bool shifted)
    {
        const int Macroblocks = (Width / H263Format.MacroblockSide) * (Height / H263Format.MacroblockSide);
        const int IntraHeaderBits = 5;
        const uint IntraHeader = 0b1_0011;
        const int InterHeaderBits = 4;
        const uint InterHeader = 0b0111;
        const int DiagonalVectorBits = 7;
        const int ByteBits = 8;
        ReadOnlySpan<byte> levels = [35, 42, 61, 83, 110, 129];
        for (var block = 0; block < Macroblocks; block++)
        {
            if (intra)
            {
                writer.Write(IntraHeader, IntraHeaderBits);
                foreach (var level in levels)
                {
                    writer.Write(level, ByteBits);
                }
            }
            else if (shifted && block == 0)
            {
                writer.Write(InterHeader, InterHeaderBits);
                writer.Write(1, DiagonalVectorBits);
            }
            else
            {
                writer.Write(1, 1);
            }
        }
    }
}
