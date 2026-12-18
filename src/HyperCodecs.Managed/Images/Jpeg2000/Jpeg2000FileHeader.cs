// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes the metadata preceding a single contiguous JPEG 2000 codestream.</summary>
internal static class Jpeg2000FileHeader
{
    /// <summary>The byte count of an ordinary box length and type.</summary>
    private const int BoxPrefix = sizeof(uint) + sizeof(uint);

    /// <summary>The image header payload size (T.800 Table I.6).</summary>
    private const int ImageHeaderBytes = 14;

    /// <summary>The number of fixed bytes in each COLR payload.</summary>
    private const int ColorPrefix = 3;

    /// <summary>The wire size of one CDEF entry.</summary>
    private const int DefinitionBytes = sizeof(ushort) + sizeof(ushort) + sizeof(ushort);

    /// <summary>The wire type of the JP2 header box.</summary>
    private const uint ImageHeaderBox = 0x6A703268;

    /// <summary>The wire type of the image header payload.</summary>
    private const uint ImageInformationBox = 0x69686472;

    /// <summary>The wire type of the component bit-depth table.</summary>
    private const uint ComponentDepthBox = 0x62706363;

    /// <summary>The wire type of the colour specification box.</summary>
    private const uint ColorBox = 0x636F6C72;

    /// <summary>The wire type of the channel definition box.</summary>
    private const uint ChannelBox = 0x63646566;

    /// <summary>The wire type of the contiguous codestream box.</summary>
    private const uint CodestreamBox = 0x6A703263;

    /// <summary>The wire type of the reader requirements box.</summary>
    private const uint RequirementsBox = 0x72726571;

    /// <summary>The JPX reader feature required by chroma-key opacity.</summary>
    private const ushort ChromaKeyFeature = 11;

    /// <summary>Writes the file and image headers after checking the colour declaration.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="size">The reference-grid image size.</param>
    /// <param name="planes">The validated native component descriptors.</param>
    /// <param name="wrapper">The requested metadata and file format.</param>
    /// <param name="reversible">Whether the sample codes are preserved by the codestream.</param>
    /// <param name="token">Cancels profile validation and writing.</param>
    internal static void Write(
        IBufferWriter<byte> destination,
        ImageSize size,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        in Jpeg2000FileHeaderWrapper wrapper,
        bool reversible,
        CancellationToken token)
    {
        var registration = wrapper.Options.LayerRegistration;
        ValidateLayerRegistration(registration, wrapper.Jpx);
        if (wrapper.HasNonlinearity)
        {
            foreach (ref readonly var plane in planes)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThan(plane.Precision.Bits, Jpeg2000SamplePrecision.MaximumDeclaredBits, nameof(planes));
            }
        }

        var keyLength = Jpeg2000ChromaKey.GetEncodedLength(wrapper, planes, reversible, token);
        var lab = wrapper.Options.CieLabParameters;
        if (lab.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(wrapper.Options.ColorSpace, Jpeg2000ColorSpace.CieLab, nameof(Jpeg2000FileOptions.CieLabParameters));
        }

        var color = ResolveColor(planes, wrapper, token);
        var bits = GetCommonPrecision(planes);
        var metadata = new Header(planes.Length, bits, wrapper.Options.Opacity);
        var profile = wrapper.Options.IccProfile.Span;
        var colorLength = ColorPrefix + Math.Max(profile.Length, sizeof(uint)) + (color.ExplicitParameters ? Jpeg2000CieLabWire.Length : 0);
        var length = checked(BoxPrefix + ContentSize(metadata, colorLength));
        destination.Write(Jpeg2000Image.Jp2Signature);
        WriteFileType(destination, color, wrapper, OpacityFeature(metadata.Opacity, keyLength != 0), registration is { IsIdentity: false });
        WriteBoxPrefix(destination, ImageHeaderBox, (uint)length);
        WriteImageInformation(destination, size, metadata);
        if (bits == byte.MaxValue)
        {
            WriteComponentDepths(destination, planes);
        }

        WriteColor(destination, color, profile, lab.GetValueOrDefault(), colorLength, wrapper.Jpx);
        if (metadata.Opacity != Jpeg2000AlphaAssociation.None)
        {
            WriteChannelDefinitions(destination, metadata);
        }

        if (registration.HasValue || keyLength != 0)
        {
            WriteLayer(destination, registration, wrapper.Options.ChromaKey.Span, planes, keyLength);
        }

        // The contiguous codestream is the final, top-level box (T.800 I.4).
        WriteBoxPrefix(destination, CodestreamBox, 0);
    }

    /// <summary>Maps ICC.1 device-colour signatures to component counts.</summary>
    /// <param name="signature">The ICC device data space.</param>
    /// <returns>The number of colour channels, or zero for an unsupported signature.</returns>
    internal static int ProfileChannelCount(uint signature)
    {
        const uint Gray = 0x47524159;
        const uint CyanMagentaYellowBlack = 0x434D594B;
        const uint RedGreenBlue = 0x52474220;
        const uint Xyz = 0x58595A20;
        const uint Lab = 0x4C616220;
        const uint Luv = 0x4C757620;
        const uint LumaChroma = 0x59436272;
        const uint Yxy = 0x59787920;
        const uint HueSaturationValue = 0x48535620;
        const uint HueLightnessSaturation = 0x484C5320;
        const uint CyanMagentaYellow = 0x434D5920;
        const uint ColorSuffix = 0x00434C52;
        const uint SuffixMask = 0x00FFFFFF;
        const int SignatureShift = 24;
        const int InkChannels = 4;
        return signature switch
        {
            Gray => 1,
            CyanMagentaYellowBlack => InkChannels,
            RedGreenBlue or Xyz or Lab or Luv or LumaChroma or Yxy or HueSaturationValue or HueLightnessSaturation or CyanMagentaYellow => Jpeg2000Header.ColorComponents,
            _ when (signature & SuffixMask) == ColorSuffix => MultiInkChannels((byte)(signature >> SignatureShift)),
            _ => 0,
        };
    }

    /// <summary>Reads the hexadecimal count from an ICC nCLR signature.</summary>
    /// <param name="digit">The first byte of the signature.</param>
    /// <returns>The number of device components, or zero for a reserved value.</returns>
    internal static int MultiInkChannels(byte digit)
    {
        const int HexadecimalTen = 10;
        return digit switch
        {
            >= (byte)'2' and <= (byte)'9' => digit - '0',
            >= (byte)'A' and <= (byte)'F' => digit - 'A' + HexadecimalTen,
            _ => 0,
        };
    }

    /// <summary>Writes the opacity key and registration in the same JPX layer header.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="registration">The optional grid placement of codestream zero.</param>
    /// <param name="key">The native colour codes, or empty when opacity does not use a key.</param>
    /// <param name="planes">The declared source precisions.</param>
    /// <param name="keyLength">The length of the OPCT payload, or zero when there is no key.</param>
    private static void WriteLayer(IBufferWriter<byte> destination, Jpeg2000LayerRegistration? registration, ReadOnlySpan<long> key, ReadOnlySpan<Jpeg2000ComponentPlane> planes, int keyLength)
    {
        const uint LayerHeader = 0x6A706C68;
        const uint OpacityBox = 0x6F706374;
        var registrationBytes = registration.HasValue ? BoxPrefix + Jpeg2000LayerRegistrationBox.PayloadBytes : 0;
        var opacityBytes = keyLength != 0 ? BoxPrefix + keyLength : 0;
        WriteBoxPrefix(destination, LayerHeader, (uint)(BoxPrefix + registrationBytes + opacityBytes));
        if (keyLength != 0)
        {
            Jpeg2000ChromaKey.Write(key, planes, GetBox(destination, OpacityBox, keyLength));
            destination.Advance(opacityBytes);
        }

        if (registration is { } layer)
        {
            WriteLayerRegistration(destination, layer);
        }
    }

    /// <summary>Checks that the requested layer registration is legal before writing file bytes.</summary>
    /// <param name="registration">The optional registered JPX grid.</param>
    /// <param name="jpx">Whether the target wrapper is JPX.</param>
    /// <exception cref="ArgumentOutOfRangeException">The requested registration is incompatible with the wrapper or has an invalid grid.</exception>
    private static void ValidateLayerRegistration(Jpeg2000LayerRegistration? registration, bool jpx)
    {
        if (registration is { } layer && (!jpx || !layer.IsValid))
        {
            throw new ArgumentOutOfRangeException(nameof(registration), "Layer registration requires JPX, positive scales and in-cell offsets.");
        }
    }

    /// <summary>Writes one CREG entry for codestream zero (T.801 M.11.7.7).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="registration">The validated layer-grid transform.</param>
    private static void WriteLayerRegistration(IBufferWriter<byte> destination, Jpeg2000LayerRegistration registration)
    {
        var target = GetBox(destination, Jpeg2000LayerRegistrationBox.BoxType, Jpeg2000LayerRegistrationBox.PayloadBytes);
        BinaryPrimitives.WriteUInt16BigEndian(target, registration.GridX);
        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(ushort)..], registration.GridY);
        BinaryPrimitives.WriteUInt16BigEndian(target[sizeof(uint)..], 0);
        target[^sizeof(uint)] = registration.StepX;
        target[^(sizeof(ushort) + 1)] = registration.StepY;
        target[^sizeof(ushort)] = registration.OffsetX;
        target[^1] = registration.OffsetY;
        destination.Advance(BoxPrefix + Jpeg2000LayerRegistrationBox.PayloadBytes);
    }

    /// <summary>Checks the profile or enumerated colour space against the sampled components.</summary>
    /// <param name="planes">The colour components followed by optional opacity.</param>
    /// <param name="wrapper">The target format and colour declaration.</param>
    /// <param name="token">Cancels validation of the ICC tag directory.</param>
    /// <returns>The resolved colour method and enumeration.</returns>
    private static Color ResolveColor(ReadOnlySpan<Jpeg2000ComponentPlane> planes, in Jpeg2000FileHeaderWrapper wrapper, CancellationToken token)
    {
        var opacity = wrapper.Options.Opacity;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)opacity, (uint)Jpeg2000AlphaAssociation.Premultiplied);
        var colors = opacity == Jpeg2000AlphaAssociation.None ? planes : planes[..^1];
        ArgumentOutOfRangeException.ThrowIfZero(colors.Length, nameof(planes));
        if (opacity != Jpeg2000AlphaAssociation.None)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(planes[^1].Precision.Signed, true, nameof(planes));
        }

        var space = wrapper.Options.ColorSpace;
        var profile = wrapper.Options.IccProfile.Span;
        if (!profile.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(space, Jpeg2000ColorSpace.Automatic, nameof(Jpeg2000FileOptions.ColorSpace));
            ValidateProfile(profile, colors.Length, wrapper.Jpx, token);
            return new(wrapper.Jpx ? Jpeg2000ColorMethod.AnyIcc : Jpeg2000ColorMethod.RestrictedIcc, space, false);
        }

        return ResolveEnumeration(colors, space, wrapper.Jpx) with { ExplicitParameters = wrapper.Options.CieLabParameters.HasValue };
    }

    /// <summary>Resolves the colour identifier and validates the Annex I numerical range.</summary>
    /// <param name="colors">The colour planes, without opacity.</param>
    /// <param name="space">The requested or automatic enumeration.</param>
    /// <param name="jpx">Whether the caller requested the JPX extension.</param>
    /// <returns>The validated enumerated declaration.</returns>
    /// <exception cref="ArgumentException">An ICC profile is required for this component count.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The colour space is not legal for the requested format.</exception>
    private static Color ResolveEnumeration(ReadOnlySpan<Jpeg2000ComponentPlane> colors, Jpeg2000ColorSpace space, bool jpx)
    {
        const int InkChannels = 4;
        var resolved = space == Jpeg2000ColorSpace.Automatic
            ? colors.Length switch
            {
                1 => Jpeg2000ColorSpace.Grayscale,
                Jpeg2000Header.ColorComponents => Jpeg2000ColorSpace.Srgb,
                InkChannels when jpx => Jpeg2000ColorSpace.CyanMagentaYellowBlack,
                _ => throw new ArgumentException("Specify an ICC profile for this number of JPEG 2000 components.", nameof(colors)),
            }
            : space;
        var count = resolved switch
        {
            Jpeg2000ColorSpace.Grayscale => 1,
            Jpeg2000ColorSpace.Srgb or Jpeg2000ColorSpace.Sycc => Jpeg2000Header.ColorComponents,
            Jpeg2000ColorSpace.CieLab or Jpeg2000ColorSpace.ExtendedSycc or Jpeg2000ColorSpace.ExtendedSrgb or Jpeg2000ColorSpace.RommRedGreenBlue when jpx
                => Jpeg2000Header.ColorComponents,
            Jpeg2000ColorSpace.CyanMagentaYellowBlack when jpx => InkChannels,
            _ => throw new ArgumentOutOfRangeException(nameof(space), "This colour space is not defined for the requested JPEG 2000 format."),
        };
        ArgumentOutOfRangeException.ThrowIfNotEqual(colors.Length, count, nameof(colors));
        ValidateEnumerationPrecision(colors, resolved);
        return new(Jpeg2000ColorMethod.Enumerated, resolved, false);
    }

    /// <summary>Checks colour channels that must use unsigned codes in the selected wrapper.</summary>
    /// <param name="colors">The colour planes, without opacity.</param>
    /// <param name="space">The selected colour encoding.</param>
    private static void ValidateEnumerationPrecision(ReadOnlySpan<Jpeg2000ComponentPlane> colors, Jpeg2000ColorSpace space)
    {
        if (space is Jpeg2000ColorSpace.CieLab or Jpeg2000ColorSpace.ExtendedSrgb or Jpeg2000ColorSpace.RommRedGreenBlue)
        {
            return;
        }

        foreach (ref readonly var plane in colors)
        {
            ArgumentOutOfRangeException.ThrowIfEqual(plane.Precision.Signed, true, nameof(colors));
        }
    }

    /// <summary>Validates the ICC.1 channel model and the restrictions on JP2 method 2.</summary>
    /// <param name="source">The complete ICC payload.</param>
    /// <param name="components">The number of colour planes.</param>
    /// <param name="jpx">Whether to use JPX method 3 instead of restricted ICC.</param>
    /// <param name="token">Cancels profile validation.</param>
    /// <exception cref="ArgumentException">The ICC profile has an incompatible connection space or class.</exception>
    private static void ValidateProfile(ReadOnlySpan<byte> source, int components, bool jpx, CancellationToken token)
    {
        const uint Xyz = 0x58595A20;
        const uint Lab = 0x4C616220;
        const uint InputClass = 0x73636E72;
        const uint DisplayClass = 0x6D6E7472;
        var profile = IccProfile.Read(source, token);
        var header = profile.Header;
        ArgumentOutOfRangeException.ThrowIfNotEqual(header.Length, source.Length, nameof(source));
        ArgumentOutOfRangeException.ThrowIfNotEqual(ProfileChannelCount(header.ColorSpace), components, nameof(components));
        if (header.ProfileConnectionSpace is not (Xyz or Lab))
        {
            throw new ArgumentException("A JPEG 2000 ICC profile must convert the samples to XYZ or Lab.", nameof(source));
        }

        if (jpx)
        {
            return;
        }

        if (header.ProfileConnectionSpace != Xyz || header.DeviceClass is not (InputClass or DisplayClass))
        {
            throw new ArgumentException("A restricted JP2 ICC profile must be a grayscale or matrix input or display profile with XYZ PCS.", nameof(source));
        }

        _ = IccMatrixTransform.Read(profile, token);
    }

    /// <summary>Returns the IHDR BPC value, including its signedness bit.</summary>
    /// <param name="planes">The native components in codestream order.</param>
    /// <returns>The common descriptor or 255 when BPCC is required.</returns>
    private static byte GetCommonPrecision(ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        var descriptor = planes[0].Precision.Descriptor;
        foreach (ref readonly var plane in planes[1..])
        {
            if (plane.Precision.Descriptor != descriptor)
            {
                return byte.MaxValue;
            }
        }

        return descriptor;
    }

    /// <summary>Measures the full children of JP2H, including their box prefixes.</summary>
    /// <param name="header">The image metadata layout.</param>
    /// <param name="colorLength">The COLR payload size.</param>
    /// <returns>The JP2H payload length.</returns>
    private static int ContentSize(in Header header, int colorLength)
    {
        var components = header.Precision == byte.MaxValue ? BoxPrefix + header.Components : 0;
        var definitions = header.Opacity == Jpeg2000AlphaAssociation.None ? 0 : BoxPrefix + sizeof(ushort) + (header.Components * DefinitionBytes);
        return checked(BoxPrefix + ImageHeaderBytes + components + BoxPrefix + colorLength + definitions);
    }

    /// <summary>Writes FTYP and the mandatory JPX reader requirements box where applicable (T.801 M.8 and M.11.1).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="color">The resolved colour declaration.</param>
    /// <param name="wrapper">The target wrapper and codestream capabilities.</param>
    /// <param name="opacityFeature">The declared opacity reader feature.</param>
    /// <param name="registered">Whether the layer needs nonidentity registration.</param>
    private static void WriteFileType(IBufferWriter<byte> destination, Color color, in Jpeg2000FileHeaderWrapper wrapper, ushort opacityFeature, bool registered)
    {
        ReadOnlySpan<byte> jp2 = [0, 0, 0, 20, 0x66, 0x74, 0x79, 0x70, 0x6A, 0x70, 0x32, 0x20, 0, 0, 0, 0, 0x6A, 0x70, 0x32, 0x20];
        ReadOnlySpan<byte> jph = [0, 0, 0, 20, 0x66, 0x74, 0x79, 0x70, 0x6A, 0x70, 0x68, 0x20, 0, 0, 0, 0, 0x6A, 0x70, 0x68, 0x20];
        if (!wrapper.Jpx)
        {
            destination.Write(wrapper.HighThroughput ? jph : jp2);
            return;
        }

        ReadOnlySpan<byte> extended = [0, 0, 0, 20, 0x66, 0x74, 0x79, 0x70, 0x6A, 0x70, 0x78, 0x20, 0, 0, 0, 1, 0x6A, 0x70, 0x78, 0x20];
        ReadOnlySpan<byte> baseline = [0, 0, 0, 24, 0x66, 0x74, 0x79, 0x70, 0x6A, 0x70, 0x78, 0x20, 0, 0, 0, 1, 0x6A, 0x70, 0x78, 0x20, 0x6A, 0x70, 0x78, 0x62];
        destination.Write(registered || color.Space == Jpeg2000ColorSpace.CyanMagentaYellowBlack || opacityFeature == ChromaKeyFeature ? extended : baseline);
        WriteRequirements(destination, color, opacityFeature, registered, wrapper.HasNonlinearity);
    }

    /// <summary>Writes independent required features for a single, contiguous, noncomposited image (T.801 Table M.14).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="color">The declared colour feature.</param>
    /// <param name="opacityFeature">The declared opacity reader feature.</param>
    /// <param name="registered">Whether the layer needs scaling or translation within its grid.</param>
    /// <param name="nonlinear">Whether decoding requires the Annex K extension.</param>
    private static void WriteRequirements(IBufferWriter<byte> destination, Color color, ushort opacityFeature, bool registered, bool nonlinear)
    {
        const ushort PartOneCoding = 5;
        const ushort BaselinePartTwoCoding = 72;
        const ushort Contiguous = 12;
        const ushort StandaloneLayer = 18;
        const ushort NoAnimation = 24;
        const ushort NoScale = 31;
        const ushort InLayerScale = 32;
        const int DecodeOffset = 2;
        const int StandardCountOffset = DecodeOffset + 1;
        const int FirstFeatureOffset = StandardCountOffset + sizeof(ushort);
        const int FixedBytes = FirstFeatureOffset + sizeof(ushort);
        const int EntryBytes = sizeof(ushort) + 1;
        var codestreamFeature = nonlinear ? BaselinePartTwoCoding : PartOneCoding;
        ReadOnlySpan<ushort> features = [codestreamFeature, Contiguous, StandaloneLayer, NoAnimation, registered ? InLayerScale : NoScale, opacityFeature, ColorFeature(color)];
        var length = FixedBytes + (features.Length * EntryBytes);
        var target = GetBox(destination, RequirementsBox, length);
        var mask = (byte)((1 << features.Length) - 1);
        target[0] = 1;
        target[1] = mask;
        target[DecodeOffset] = mask;
        BinaryPrimitives.WriteUInt16BigEndian(target[StandardCountOffset..], (ushort)features.Length);
        var offset = FirstFeatureOffset;
        for (var index = 0; index < features.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(target[offset..], features[index]);
            target[offset + sizeof(ushort)] = (byte)(1 << index);
            offset += EntryBytes;
        }

        BinaryPrimitives.WriteUInt16BigEndian(target[offset..], 0);
        destination.Advance(BoxPrefix + length);
    }

    /// <summary>Chooses the T.801 reader feature for the requested opacity association.</summary>
    /// <param name="opacity">The opacity declaration.</param>
    /// <param name="hasKey">Whether opacity is derived from a native colour code.</param>
    /// <returns>The corresponding T.801 Table M.14 identifier.</returns>
    private static ushort OpacityFeature(Jpeg2000AlphaAssociation opacity, bool hasKey)
    {
        const ushort NoOpacity = 8;
        const ushort Straight = 9;
        const ushort Premultiplied = 10;
        return hasKey ? ChromaKeyFeature : opacity switch
        {
            Jpeg2000AlphaAssociation.Straight => Straight,
            Jpeg2000AlphaAssociation.Premultiplied => Premultiplied,
            _ => NoOpacity,
        };
    }

    /// <summary>Chooses the T.801 reader feature for the written colour method.</summary>
    /// <param name="color">The resolved colour declaration.</param>
    /// <returns>The corresponding T.801 Table M.14 identifier.</returns>
    private static ushort ColorFeature(Color color)
    {
        const ushort AnyIcc = 44;
        const ushort Srgb = 45;
        const ushort Gray = 46;
        const ushort CyanMagentaYellowBlack = 55;
        const ushort DefaultLab = 56;
        const ushort ExplicitLab = 57;
        const ushort ExtendedSrgb = 60;
        const ushort RommRedGreenBlue = 61;
        const ushort Sycc = 70; // T.801 (2002) Corrigendum 3; retained for legacy JPX readers.
        const ushort ExtendedSycc = 71;
        if (color.Method == Jpeg2000ColorMethod.AnyIcc)
        {
            return AnyIcc;
        }

        // Only the validated spaces reach this point, so a chain of comparisons avoids a jump table slot for every undefined code between them.
        var space = color.Space;
        if (space == Jpeg2000ColorSpace.Grayscale)
        {
            return Gray;
        }

        if (space == Jpeg2000ColorSpace.Sycc)
        {
            return Sycc;
        }

        if (space == Jpeg2000ColorSpace.ExtendedSycc)
        {
            return ExtendedSycc;
        }

        if (space == Jpeg2000ColorSpace.ExtendedSrgb)
        {
            return ExtendedSrgb;
        }

        if (space == Jpeg2000ColorSpace.RommRedGreenBlue)
        {
            return RommRedGreenBlue;
        }

        if (space == Jpeg2000ColorSpace.CyanMagentaYellowBlack)
        {
            return CyanMagentaYellowBlack;
        }

        if (space == Jpeg2000ColorSpace.CieLab)
        {
            return color.ExplicitParameters ? ExplicitLab : DefaultLab;
        }

        return Srgb;
    }

    /// <summary>Writes the IHDR geometry and common precision (T.800 I.5.3.1).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="size">The reference-grid dimensions.</param>
    /// <param name="header">The component count and precision.</param>
    private static void WriteImageInformation(IBufferWriter<byte> destination, ImageSize size, in Header header)
    {
        const byte Jpeg2000Compression = 7;
        const int PrecisionOffset = sizeof(uint) + sizeof(uint) + sizeof(ushort);
        var target = GetBox(destination, ImageInformationBox, ImageHeaderBytes);
        BinaryPrimitives.WriteUInt32BigEndian(target, (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(target[sizeof(uint)..], (uint)size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(target[(sizeof(uint) + sizeof(uint))..], (ushort)header.Components);
        target[PrecisionOffset] = header.Precision;
        target[PrecisionOffset + 1] = Jpeg2000Compression;
        target[(PrecisionOffset + sizeof(ushort))..].Clear();
        destination.Advance(BoxPrefix + ImageHeaderBytes);
    }

    /// <summary>Writes the BPCC precisions in codestream order (T.800 I.5.3.2).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="planes">The native component descriptors.</param>
    private static void WriteComponentDepths(IBufferWriter<byte> destination, ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        var target = GetBox(destination, ComponentDepthBox, planes.Length);
        for (var index = 0; index < planes.Length; index++)
        {
            target[index] = planes[index].Precision.Descriptor;
        }

        destination.Advance(BoxPrefix + planes.Length);
    }

    /// <summary>Writes COLR for an enumerated or ICC-defined colour space (T.800 I.5.3.3 and T.801 M.11.7.2).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="color">The resolved colour declaration.</param>
    /// <param name="profile">The optional ICC profile.</param>
    /// <param name="lab">The optional CIELab parameters.</param>
    /// <param name="length">The complete COLR payload size.</param>
    /// <param name="jpx">Whether this box follows the JPX approximation rules.</param>
    private static void WriteColor(IBufferWriter<byte> destination, Color color, ReadOnlySpan<byte> profile, in Jpeg2000CieLabParameters lab, int length, bool jpx)
    {
        const int ApproximationOffset = ColorPrefix - 1;
        var target = GetBox(destination, ColorBox, profile.IsEmpty ? length : ColorPrefix, length);
        target[0] = (byte)color.Method;
        target[1] = 0;
        target[ApproximationOffset] = jpx ? (byte)1 : (byte)0;
        if (profile.IsEmpty)
        {
            BinaryPrimitives.WriteUInt32BigEndian(target[ColorPrefix..], (uint)color.Space);
            if (color.ExplicitParameters)
            {
                Jpeg2000CieLabWire.Write(lab, target[(ColorPrefix + sizeof(uint))..]);
            }

            destination.Advance(BoxPrefix + length);
            return;
        }

        destination.Advance(BoxPrefix + ColorPrefix);
        destination.Write(profile);
    }

    /// <summary>Writes CDEF with the final channel associated with the whole image (T.800 I.5.3.6).</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="header">The component count and opacity type.</param>
    private static void WriteChannelDefinitions(IBufferWriter<byte> destination, in Header header)
    {
        var length = sizeof(ushort) + (header.Components * DefinitionBytes);
        var target = GetBox(destination, ChannelBox, length);
        BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)header.Components);
        var colors = header.Components - 1;
        var offset = sizeof(ushort);
        for (var index = 0; index <= colors; index++)
        {
            var entry = target[offset..];
            var isOpacity = index == colors;
            BinaryPrimitives.WriteUInt16BigEndian(entry, (ushort)index);
            BinaryPrimitives.WriteUInt16BigEndian(entry[sizeof(ushort)..], isOpacity ? (ushort)header.Opacity : (ushort)0);
            BinaryPrimitives.WriteUInt16BigEndian(entry[sizeof(uint)..], isOpacity ? (ushort)0 : (ushort)(index + 1));
            offset += DefinitionBytes;
        }

        destination.Advance(BoxPrefix + length);
    }

    /// <summary>Writes an empty prefix whose payload will follow in the stream.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="length">The complete length, or zero for a final box extending to EOF.</param>
    private static void WriteBoxPrefix(IBufferWriter<byte> destination, uint type, uint length)
    {
        PutBoxPrefix(destination.GetSpan(BoxPrefix), type, length);
        destination.Advance(BoxPrefix);
    }

    /// <summary>Writes the box prefix and supplies its uncommitted payload.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="type">The box type.</param>
    /// <param name="length">The length of its payload.</param>
    /// <returns>The payload span.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Span<byte> GetBox(IBufferWriter<byte> destination, uint type, int length) => GetBox(destination, type, length, length);

    /// <summary>Writes the box prefix without requiring all of its payload to fit one writer span.</summary>
    /// <param name="destination">The file writer.</param>
    /// <param name="type">The box type.</param>
    /// <param name="initialLength">The bytes to request immediately.</param>
    /// <param name="length">The declared payload length.</param>
    /// <returns>The initial payload span.</returns>
    private static Span<byte> GetBox(IBufferWriter<byte> destination, uint type, int initialLength, int length)
    {
        var buffer = destination.GetSpan(BoxPrefix + initialLength);
        PutBoxPrefix(buffer, type, (uint)(BoxPrefix + length));
        return buffer.Slice(BoxPrefix, initialLength);
    }

    /// <summary>Writes the two integers in an ordinary ISO box prefix.</summary>
    /// <param name="target">The first eight bytes of the box.</param>
    /// <param name="type">The four-byte type.</param>
    /// <param name="length">The declared box length.</param>
    private static void PutBoxPrefix(Span<byte> target, uint type, uint length)
    {
        BinaryPrimitives.WriteUInt32BigEndian(target, length);
        BinaryPrimitives.WriteUInt32BigEndian(target[sizeof(uint)..], type);
    }

    /// <summary>A validated colour declaration.</summary>
    /// <param name="Method">The COLR method byte.</param>
    /// <param name="Space">The enumeration, or Automatic for an ICC profile.</param>
    /// <param name="ExplicitParameters">Whether the enumeration includes additional parameters.</param>
    private readonly record struct Color(Jpeg2000ColorMethod Method, Jpeg2000ColorSpace Space, bool ExplicitParameters);

    /// <summary>Describes the native image header and its optional children.</summary>
    /// <param name="Components">The colour and opacity plane count.</param>
    /// <param name="Precision">The IHDR BPC value.</param>
    /// <param name="Opacity">The optional final component's association.</param>
    private readonly record struct Header(int Components, byte Precision, Jpeg2000AlphaAssociation Opacity);
}
