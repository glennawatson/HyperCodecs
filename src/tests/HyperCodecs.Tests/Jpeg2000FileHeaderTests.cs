// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Icc;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Verifies native JPEG 2000 file wrappers and byte-first raster input.</summary>
public sealed class Jpeg2000FileHeaderTests
{
    /// <summary>The occupied bytes of the JPEG 2000 signature box.</summary>
    private const int SignatureBytes = 12;

    /// <summary>The start of an ordinary box's payload.</summary>
    private const int PrefixBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The method, precedence and approximation prefix of a colour box.</summary>
    private const int ColorPrefix = 3;

    /// <summary>Checks that header geometry, mixed precision and opacity describe the original planes.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarJp2_GrayAndOpacity_DescribeNativePrecision(CancellationToken token)
    {
        const int Width = 3;
        const int Height = 2;
        const int Area = Width * Height;
        const int Depth = 16;
        var size = new ImageSize(Width, Height);
        int[] samples = [0, 0x8000, 0xABCD, 0xFFFF, 1, 0x9999, 0x24, 0xFF, 0xE3, 1, 0, 0x80];
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(Depth, false)), new(size, Area, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, false))];
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarJp2(samples, size, planes, Jpeg2000EncodingOptions.Default, new(default, Jpeg2000AlphaAssociation.Straight, default), output, token);
        var header = FindBox(output.WrittenSpan[SignatureBytes..], "jp2h"u8);
        ReadOnlySpan<byte> imageInformation = [0, 0, 0, Height, 0, 0, 0, Width, 0, 0x02, 0xFF, 0x07, 0, 0];
        ReadOnlySpan<byte> depths = [0x0F, 0x07];
        ReadOnlySpan<byte> gray = [1, 0, 0, 0, 0, 0, 0x11];
        ReadOnlySpan<byte> definitions = [0, 0x02, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0, 0];
        var matchesHeader = FindBox(header, "ihdr"u8).SequenceEqual(imageInformation);
        var matchesDepth = FindBox(header, "bpcc"u8).SequenceEqual(depths);
        var matchesColor = FindBox(header, "colr"u8).SequenceEqual(gray);
        var matchesOpacity = FindBox(header, "cdef"u8).SequenceEqual(definitions);
        await Assert.That(matchesHeader).IsTrue();
        await Assert.That(matchesDepth).IsTrue();
        await Assert.That(matchesColor).IsTrue();
        await Assert.That(matchesOpacity).IsTrue();
        await Assert.That(Reconstructs(output, samples, token)).IsTrue();
    }

    /// <summary>Verifies wide native samples and file metadata after reversible transform and packetization.</summary>
    /// <param name="depth">The number of native bits per sample.</param>
    /// <param name="signed">Whether the component uses signed samples.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The native precision and reconstructed sample assertions.</returns>
    [Test]
    [Arguments(17, false)]
    [Arguments(20, true)]
    [Arguments(24, false)]
    [Arguments(24, true)]
    public async Task EncodePlanar_WideReversible_PreservesNativeSamples(int depth, bool signed, CancellationToken token)
    {
        const int Width = 67;
        const int Height = 31;
        const int Levels = 3;
        var size = new ImageSize(Width, Height);
        var precision = new Jpeg2000SamplePrecision(depth, signed);
        var range = 1 << depth;
        var minimum = signed ? -(range >> 1) : 0;
        var random = new SeededRandom(depth);
        var samples = new int[Width * Height];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = random.Next(range) + minimum;
        }

        samples[0] = minimum;
        samples[^1] = range + minimum - 1;
        var output = new ArrayBufferWriter<byte>();
        var settings = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels };
        ReadOnlySpan<Jpeg2000ComponentPlane> planes = [new(size, 0, 0, 0, 1, 1, precision)];
        if (signed)
        {
            Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, settings, output, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePlanarJp2(samples, size, planes, settings, default, output, token);
        }

        Span<Jpeg2000ComponentPlane> decodedPlanes = stackalloc Jpeg2000ComponentPlane[1];
        _ = Jpeg2000Decoder.GetPlanarInformation(output.WrittenSpan, decodedPlanes, token);
        var decodedPrecision = decodedPlanes[0].Precision;
        await Assert.That(decodedPrecision).IsEqualTo(precision);
        await Assert.That(Reconstructs(output, samples, token)).IsTrue();
    }

    /// <summary>Checks CMYK JPX branding, reader requirements and 16-bit big-endian sample preservation.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_CyanMagentaYellowBlack_WritesPartTwoMetadata(CancellationToken token)
    {
        const int Width = 23;
        const int Height = 15;
        const int Ink = 4;
        const int Depth = 16;
        const int Seed = 456;
        const byte FullMask = 0x7F;
        const int LastFeature = 0x17;
        const ushort CyanMagentaYellowBlackFeature = 55;
        var layout = new Jpeg2000PackedLayout(new(Width, Height), Ink, Depth);
        var (packed, expected) = MakeSamples(layout, Seed);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(packed, layout, Jpeg2000EncodingOptions.Default, default, output, token);
        var boxes = output.WrittenSpan[SignatureBytes..];
        var header = FindBox(boxes, "jp2h"u8);
        var requirements = FindBox(boxes, "rreq"u8);
        ReadOnlySpan<byte> brand = [.. "jpx "u8, 0, 0, 0, 1, .. "jpx "u8];
        ReadOnlySpan<byte> cyanMagentaYellowBlack = [1, 0, 1, 0, 0, 0, 0x0C];
        var matchesBrand = FindBox(boxes, "ftyp"u8).SequenceEqual(brand);
        var mask = requirements[1];
        var colorFeature = BinaryPrimitives.ReadUInt16BigEndian(requirements[LastFeature..]);
        var uniformDepth = FindBox(header, "bpcc"u8).IsEmpty;
        var matchesColor = FindBox(header, "colr"u8).SequenceEqual(cyanMagentaYellowBlack);
        await Assert.That(matchesBrand).IsTrue();
        await Assert.That(mask).IsEqualTo(FullMask);
        await Assert.That(colorFeature).IsEqualTo(CyanMagentaYellowBlackFeature);
        await Assert.That(uniformDepth).IsTrue();
        await Assert.That(matchesColor).IsTrue();
        await Assert.That(Reconstructs(output, expected, token)).IsTrue();
        var redGreenBlueAlpha = new byte[layout.Size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(output.WrittenMemory, redGreenBlueAlpha, token)).Throws<NotSupportedException>();
    }

    /// <summary>Checks both CIELab reader features and the wire order of an explicit illuminant and offsets.</summary>
    /// <param name="explicitParameters">Whether to write all seven optional fields.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodePackedJpx_CieLab_WritesColorAndPreservesSamples(bool explicitParameters, CancellationToken token)
    {
        const int Channels = 3;
        const int LastFeature = 0x17;
        const ushort DefaultLab = 56;
        const ushort ExplicitLab = 57;
        var layout = new Jpeg2000PackedLayout(new(1, 1), Channels, Jpeg2000SamplePrecision.ByteBits);
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default) { CieLabParameters = explicitParameters ? LabParameters() : null };
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx([0x20, 0x80, 0x52], layout, Jpeg2000EncodingOptions.Default, file, output, token);

        var boxes = output.WrittenSpan[SignatureBytes..];
        var color = FindBox(FindBox(boxes, "jp2h"u8), "colr"u8);
        var feature = BinaryPrimitives.ReadUInt16BigEndian(FindBox(boxes, "rreq"u8)[LastFeature..]);
        ReadOnlySpan<byte> prefix = [1, 0, 1, 0, 0, 0, 0x0E];
        ReadOnlySpan<byte> fields = [0, 0, 0, 0x64, 0, 0, 0, 0x01, 0, 0, 0, 0xB0, 0, 0, 0, 0x90, 0, 0, 0, 0xCF, 0, 0, 0, 0x75, 0x43, 0x54, 0x1D, 0x4C];
        var matchesColor = color.StartsWith(prefix) && color[prefix.Length..].SequenceEqual(explicitParameters ? fields : []);
        var declarations = Jpeg2000Decoder.GetFileMetadata(output.WrittenSpan, token).GetColorSpecifications(token);
        var matchesParameters = declarations.MoveNext() && declarations.Current.CieLabParameters == file.CieLabParameters;

        await Assert.That(feature).IsEqualTo(explicitParameters ? ExplicitLab : DefaultLab);
        await Assert.That(matchesColor).IsTrue();
        await Assert.That(matchesParameters).IsTrue();
        await Assert.That(Reconstructs(output, [0x20, 0x80, 0x52], token)).IsTrue();
    }

    /// <summary>Writes signed chromatic channels without offsetting their stored native values.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePlanarJpx_CieLabSignedChromaticChannels_PreserveNativeValues(CancellationToken token)
    {
        const int BlueYellowOffset = 2;
        const int Depth = Jpeg2000SamplePrecision.ByteBits;
        var size = new ImageSize(1, 1);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(Depth, false)), new(size, 1, 0, 0, 1, 1, new(Depth, true)), new(size, BlueYellowOffset, 0, 0, 1, 1, new(Depth, true))];
        var output = new ArrayBufferWriter<byte>();
        var file = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default);
        Jpeg2000Encoder.EncodePlanarJpx([0xA0, sbyte.MinValue, sbyte.MaxValue], size, planes, Jpeg2000EncodingOptions.Default, file, output, token);

        var metadata = Jpeg2000Decoder.GetFileMetadata(output.WrittenSpan, token);
        var signed = metadata.GetChannelPrecision(1).Signed && metadata.GetChannelPrecision(BlueYellowOffset).Signed;
        await Assert.That(signed).IsTrue();
        await Assert.That(Reconstructs(output, [0xA0, sbyte.MinValue, sbyte.MaxValue], token)).IsTrue();
    }

    /// <summary>Rejects CIELab in JP2 and rejects attaching CIELab fields to another enumeration.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacked_InvalidCieLabDeclaration_DoesNotPublish(CancellationToken token)
    {
        const int Channels = 3;
        var layout = new Jpeg2000PackedLayout(new(1, 1), Channels, Jpeg2000SamplePrecision.ByteBits);
        var output = new ArrayBufferWriter<byte>();
        var lab = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CieLab, default, default) { CieLabParameters = LabParameters() };
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2([0, 0, 0], layout, Jpeg2000EncodingOptions.Default, lab, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJpx([0, 0, 0], layout, Jpeg2000EncodingOptions.Default, lab with { ColorSpace = Jpeg2000ColorSpace.Srgb }, output, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects a partial or oversized CIELab parameter block before exposing it.</summary>
    /// <param name="length">The number of bytes after the CIELab enumeration.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jpeg2000CieLabWire.Length - 1)]
    [Arguments(Jpeg2000CieLabWire.Length + 1)]
    public async Task ReadCieLab_WrongParameterLength_Throws(int length)
    {
        var bytes = new byte[ColorPrefix + sizeof(uint) + length];
        bytes[0] = (byte)Jpeg2000ColorMethod.Enumerated;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(ColorPrefix), (uint)Jpeg2000ColorSpace.CieLab);
        await Assert.That(() => ReadCieLab(bytes)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that decoding and re-encoding the unsigned CIELab fields preserves every byte.</summary>
    /// <param name="token">Cancels the generated cases.</param>
    [Test]
    public void CieLabParameters_GeneratedFieldBytes_RoundTrip(CancellationToken token)
    {
        const int Cases = 80;
        const int Length = Jpeg2000CieLabWire.Length;
        Gen.Byte.Array[Length].Sample(
            bytes =>
            {
                token.ThrowIfCancellationRequested();
                Span<byte> roundTrip = stackalloc byte[Length];
                Jpeg2000CieLabWire.Write(Jpeg2000CieLabWire.Read(bytes), roundTrip);
                return roundTrip.SequenceEqual(bytes);
            },
            iter: Cases,
            threads: 1);
    }

    /// <summary>Verifies that native JPX decoding preserves all four ink planes and the separate opacity plane.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_JpxCyanMagentaYellowBlackWithOpacity_PreservesFiveNativePlanes(CancellationToken token)
    {
        const int Width = 31;
        const int Height = 23;
        const int Channels = 5;
        const int Depth = 16;
        const int Seed = 713;
        var layout = new Jpeg2000PackedLayout(new(Width, Height), Channels, Depth);
        var (packed, expected) = MakeSamples(layout, Seed);
        var metadata = new Jpeg2000FileOptions(Jpeg2000ColorSpace.CyanMagentaYellowBlack, Jpeg2000AlphaAssociation.Straight, default);
        var output = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJpx(packed, layout, Jpeg2000EncodingOptions.Default, metadata, output, token);
        var precisions = new Jpeg2000SamplePrecision[Channels];
        var information = Jpeg2000Decoder.GetComponentInformation(output.WrittenSpan, precisions, token);
        var decoded = new int[information.SampleCount];
        var result = Jpeg2000Decoder.DecodeComponents(output.WrittenSpan, decoded, token);

        await Assert.That(result).IsEqualTo(information);
        await Assert.That(information.Components).IsEqualTo(Channels);
        await Assert.That(precisions[^1]).IsEqualTo(new(Depth, false));
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
        await Assert.That(Reconstructs(output, expected, token)).IsTrue();
    }

    /// <summary>Checks that ICC profiles are written unchanged with the correct method and alpha association.</summary>
    /// <param name="jpx">Whether to use Part 2 Any ICC rather than restricted ICC.</param>
    /// <param name="token">Cancels profile validation and encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EncodeWithProfile_EmbedsIccAndPremultipliedOpacity(bool jpx, CancellationToken token)
    {
        const int Channels = 4;
        const int Side = 9;
        const int Depth = 11;
        const int Seed = 199;
        const byte Restricted = 2;
        const byte AnyIcc = 3;
        var layout = new Jpeg2000PackedLayout(new(Side, Side), Channels, Depth);
        var (samples, expected) = MakePremultipliedSamples(layout, Seed);
        var profile = BuildProfile(token);
        var metadata = new Jpeg2000FileOptions(default, Jpeg2000AlphaAssociation.Premultiplied, profile);
        var output = new ArrayBufferWriter<byte>();
        WritePacked(samples, layout, metadata, jpx, Jpeg2000EncodingOptions.Default, output, token);
        var boxes = output.WrittenSpan[SignatureBytes..];
        var header = FindBox(boxes, "jp2h"u8);
        var color = FindBox(header, "colr"u8);
        ReadOnlySpan<byte> alpha = [0, 0x03, 0, 0x02, 0, 0];
        var method = color[0];
        var approximation = color[ColorPrefix - 1];
        var matchesProfile = color[ColorPrefix..].SequenceEqual(profile.Span);
        var matchesOpacity = FindBox(header, "cdef"u8).EndsWith(alpha);
        var read = Jpeg2000Decoder.GetFileMetadata(output.WrittenSpan, token);
        var descriptions = read.GetColorSpecifications(token);
        var borrowedProfile = descriptions.MoveNext() && descriptions.Current.IccProfile.SequenceEqual(profile.Span)
            && descriptions.Current.EnumeratedColorSpace == 0 && descriptions.Current.VendorData.IsEmpty
            && descriptions.Current.Method == (jpx ? Jpeg2000ColorMethod.AnyIcc : Jpeg2000ColorMethod.RestrictedIcc);
        await Assert.That(method).IsEqualTo(jpx ? AnyIcc : Restricted);
        await Assert.That(approximation).IsEqualTo(jpx ? (byte)1 : (byte)0);
        await Assert.That(matchesProfile).IsTrue();
        await Assert.That(matchesOpacity).IsTrue();
        await Assert.That(borrowedProfile).IsTrue();
        await Assert.That(Reconstructs(output, expected, token)).IsTrue();
    }

    /// <summary>Rejects incompatible colour declarations without advancing the output writer.</summary>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJp2_InvalidColourOrBuffer_DoesNotPublish(CancellationToken token)
    {
        const int Channels = 4;
        var layout = new Jpeg2000PackedLayout(new(1, 1), Channels, Jpeg2000SamplePrecision.ByteBits);
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default;
        var profile = BuildProfile(token);
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2([], layout, options, default, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2([0, 0, 0, 0], layout, options, new(Jpeg2000ColorSpace.CyanMagentaYellowBlack, default, default), writer, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2([0, 0, 0, 0], layout, options, new(default, default, profile), writer, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects invalid JPX reader requirement tables rather than reading beyond their box.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_InvalidJpxRequirementSizes_Throws(CancellationToken token)
    {
        const int JpxBaselineFileTypeBytes = 24;
        const int MaskOffset = SignatureBytes + JpxBaselineFileTypeBytes + PrefixBytes;
        const int InvalidMask = 3;
        var writer = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(1, 1), 1, 1);
        Jpeg2000Encoder.EncodePackedJpx([1], layout, Jpeg2000EncodingOptions.Default, default, writer, token);
        var file = writer.WrittenSpan.ToArray();
        var destination = new Jpeg2000ComponentPlane[1];
        file[MaskOffset] = InvalidMask;
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(file, destination, token)).Throws<InvalidDataException>();
        file[MaskOffset] = 1;
        file[MaskOffset + ColorPrefix] = byte.MaxValue;
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(file, destination, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects JPX composition, duplicate requirements and files with no contiguous codestream.</summary>
    /// <param name="token">Cancels encoding and box parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPlanarInformation_InvalidJpxBoxSequence_Throws(CancellationToken token)
    {
        const int JpxBaselineFileTypeBytes = 24;
        const int RequirementsOffset = SignatureBytes + JpxBaselineFileTypeBytes;
        var writer = new ArrayBufferWriter<byte>();
        var layout = new Jpeg2000PackedLayout(new(1, 1), 1, 1);
        Jpeg2000Encoder.EncodePackedJpx([1], layout, Jpeg2000EncodingOptions.Default, default, writer, token);
        var source = writer.WrittenSpan.ToArray();
        var imageHeader = RequirementsOffset + (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(RequirementsOffset));
        var codestream = imageHeader + (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(imageHeader));
        var planes = new Jpeg2000ComponentPlane[1];
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(source.AsSpan(0, codestream), planes, token)).Throws<InvalidDataException>();
        "free"u8.CopyTo(source.AsSpan(RequirementsOffset + sizeof(uint)));
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(source, planes, token)).Throws<InvalidDataException>();
        "rreq"u8.CopyTo(source.AsSpan(RequirementsOffset + sizeof(uint)));
        "rreq"u8.CopyTo(source.AsSpan(imageHeader + sizeof(uint)));
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(source, planes, token)).Throws<InvalidDataException>();
        "jpx "u8.CopyTo(source.AsSpan(RequirementsOffset - sizeof(uint)));
        "comp"u8.CopyTo(source.AsSpan(imageHeader + sizeof(uint)));
        await Assert.That(() => Jpeg2000Decoder.GetPlanarInformation(source, planes, token)).Throws<NotSupportedException>();
    }

    /// <summary>Checks out-of-range packed source values in both a vector row and a scalar tail.</summary>
    /// <param name="width">The number of unsigned grayscale samples per row.</param>
    /// <param name="token">Cancels sample loading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(41)]
    public async Task EncodePackedJp2_RejectsSamplesWiderThanDeclaredDepth(int width, CancellationToken token)
    {
        var samples = new byte[width];
        samples[0] = byte.MaxValue;
        var layout = new Jpeg2000PackedLayout(new(width, 1), 1, 1);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => Jpeg2000Encoder.EncodePackedJp2(samples, layout, Jpeg2000EncodingOptions.Default, default, writer, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Exercises byte and big-endian word input across tiled, odd-width and vector-tail layouts.</summary>
    /// <param name="token">Cancels generated round trips.</param>
    [Test]
    public void EncodePackedJp2_GeneratedRaster_RecoversAllComponents(CancellationToken token)
    {
        const int Cases = 80;
        const int MaximumWidth = 43;
        const int MaximumHeight = 17;
        const int MaximumChannels = 4;
        var shape = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var layouts = Gen.Select(
            shape,
            Gen.Int[1, MaximumChannels],
            Gen.Int[1, Jpeg2000SamplePrecision.MaximumNativeBits],
            static (size, channels, bits) => new Jpeg2000PackedLayout(size, channels, bits));
        Gen.Select(layouts, Gen.Int, static (layout, seed) => new PackedCase(layout, seed))
            .Sample(value => CheckPacked(value, token), iter: Cases, threads: 1);
    }

    /// <summary>Builds explicit Lab parameters with a 7,500 K illuminant.</summary>
    /// <returns>The range, offset and illuminant of each component.</returns>
    private static Jpeg2000CieLabParameters LabParameters()
    {
        const uint LightnessRange = 0x64;
        const uint GreenRedRange = 0xB0;
        const uint GreenRedOffset = 0x90;
        const uint BlueYellowRange = 0xCF;
        const uint BlueYellowOffset = 0x75;
        const uint Illuminant = 0x43541D4C;
        return new(new(LightnessRange, 1), new(GreenRedRange, GreenRedOffset), new(BlueYellowRange, BlueYellowOffset), Illuminant);
    }

    /// <summary>Reads CIELab metadata without letting the ref struct escape to an async test.</summary>
    /// <param name="bytes">The COLR payload to validate.</param>
    /// <returns>The optional CIELab parameters.</returns>
    private static Jpeg2000CieLabParameters? ReadCieLab(ReadOnlySpan<byte> bytes) => Jpeg2000ColorSpecification.Read(bytes, jpx: true).CieLabParameters;

    /// <summary>Constructs an original restricted RGB display profile using the managed ICC writer.</summary>
    /// <param name="token">Cancels writing its tags.</param>
    /// <returns>A memory view of the profile bytes.</returns>
    private static ReadOnlyMemory<byte> BuildProfile(CancellationToken token)
    {
        const double Half = 0.5;
        const double Quarter = 0.25;
        var profile = new IccRedGreenBlueDisplayProfile(
            "JP2 test display",
            "CC0",
            DateTimeOffset.UnixEpoch,
            new(1, 1, 1),
            new(new(Half, Quarter, 0), default),
            new(new(Quarter, Half, Quarter), default),
            new(new(Quarter, Quarter, Half), default));
        var writer = new ArrayBufferWriter<byte>();
        IccProfileEncoder.Encode(profile, writer, token);
        return writer.WrittenMemory;
    }

    /// <summary>Checks one generated packed source with clipped tiles and a thin edge.</summary>
    /// <param name="value">The generated packed format and value seed.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>Whether every sample survives encoding.</returns>
    private static bool CheckPacked(PackedCase value, CancellationToken token)
    {
        const int TileWidth = 17;
        const int TileHeight = 9;
        const int Levels = 2;
        const int GrayAlpha = 2;
        const int RedGreenBlueAlpha = 4;
        var (layout, seed) = value;
        var (packed, expected) = MakeSamples(layout, seed);
        var opacity = layout.Components is GrayAlpha or RedGreenBlueAlpha ? Jpeg2000AlphaAssociation.Straight : Jpeg2000AlphaAssociation.None;
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Levels, TileSize = new(TileWidth, TileHeight) };
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePackedJp2(packed, layout, options, new(default, opacity, default), writer, token);
        return Reconstructs(writer, expected, token);
    }

    /// <summary>Builds an interleaved source and its expected decoupled planes.</summary>
    /// <param name="layout">The source precision and dimensions.</param>
    /// <param name="seed">The deterministic sample seed.</param>
    /// <returns>The packed bytes and native component samples.</returns>
    private static TestSamples MakeSamples(in Jpeg2000PackedLayout layout, int seed)
    {
        var area = layout.Size.Width * layout.Size.Height;
        var count = (layout.Components * area);
        var bytes = (layout.BitsPerComponent + Jpeg2000SamplePrecision.ByteBits - 1) / Jpeg2000SamplePrecision.ByteBits;
        var packed = new byte[count * bytes];
        var expected = new int[count];
        var random = new SeededRandom(seed);
        Span<byte> word = stackalloc byte[sizeof(int)];
        for (var component = 0; component < layout.Components; component++)
        {
            for (var pixel = 0; pixel < area; pixel++)
            {
                var value = random.Next(1 << layout.BitsPerComponent);
                expected[(component * area) + pixel] = value;
                var offset = ((pixel * layout.Components) + component) * bytes;
                BinaryPrimitives.WriteInt32BigEndian(word, value);
                word[^bytes..].CopyTo(packed.AsSpan(offset));
            }
        }

        return new(packed, expected);
    }

    /// <summary>Builds native word RGBA with all colour values at or below their associated alpha.</summary>
    /// <param name="layout">The common native layout.</param>
    /// <param name="seed">The sample sequence.</param>
    /// <returns>The associated samples in both representations.</returns>
    private static TestSamples MakePremultipliedSamples(in Jpeg2000PackedLayout layout, int seed)
    {
        var (packed, expected) = MakeSamples(layout, seed);
        var (width, height) = layout.Size;
        var area = width * height;
        var colors = layout.Components - 1;
        for (var component = 0; component < colors; component++)
        {
            for (var pixel = 0; pixel < area; pixel++)
            {
                ref var value = ref expected[(component * area) + pixel];
                value = Math.Min(value, expected[(colors * area) + pixel]);
                BinaryPrimitives.WriteUInt16BigEndian(packed.AsSpan(((pixel * layout.Components) + component) * sizeof(ushort)), (ushort)value);
            }
        }

        return new(packed, expected);
    }

    /// <summary>Dispatches to the requested packed file writer.</summary>
    /// <param name="samples">The input byte or word samples.</param>
    /// <param name="layout">The native source layout.</param>
    /// <param name="file">The file colour and opacity.</param>
    /// <param name="jpx">Whether to write JPX.</param>
    /// <param name="options">The coding settings.</param>
    /// <param name="destination">The output buffer.</param>
    /// <param name="token">Cancels encoding.</param>
    private static void WritePacked(
        ReadOnlySpan<byte> samples,
        in Jpeg2000PackedLayout layout,
        in Jpeg2000FileOptions file,
        bool jpx,
        in Jpeg2000EncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken token)
    {
        if (jpx)
        {
            Jpeg2000Encoder.EncodePackedJpx(samples, layout, options, file, destination, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePackedJp2(samples, layout, options, file, destination, token);
        }
    }

    /// <summary>Checks whether the wrapped output decodes to the original native planes.</summary>
    /// <param name="writer">The encoded file.</param>
    /// <param name="expected">The reference plane values.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether every plane matches.</returns>
    private static bool Reconstructs(ArrayBufferWriter<byte> writer, ReadOnlySpan<int> expected, CancellationToken token)
    {
        var output = new int[expected.Length];
        var information = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, output, token);
        return information.SampleCount == expected.Length && output.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Gets the payload of one finite test box from its emitted length and type.</summary>
    /// <param name="source">The containing box sequence.</param>
    /// <param name="type">The four-byte box type.</param>
    /// <returns>The payload or an empty span when not present.</returns>
    private static ReadOnlySpan<byte> FindBox(ReadOnlySpan<byte> source, scoped ReadOnlySpan<byte> type)
    {
        while (source.Length >= PrefixBytes)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(source);
            if (length == 0)
            {
                length = source.Length;
            }

            if (source.Slice(sizeof(uint), sizeof(uint)).SequenceEqual(type))
            {
                return source[PrefixBytes..length];
            }

            source = source[length..];
        }

        return default;
    }

    /// <summary>A generated packed encoder case.</summary>
    /// <param name="Layout">The native input shape.</param>
    /// <param name="Seed">The sample value seed.</param>
    private readonly record struct PackedCase(Jpeg2000PackedLayout Layout, int Seed);

    /// <summary>The two representations of one test image.</summary>
    /// <param name="Packed">The input byte or word samples.</param>
    /// <param name="Expected">The reconstructed integer planes.</param>
    private sealed record TestSamples(byte[] Packed, int[] Expected);
}
