// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.JpegXt;

/// <summary>The supported colour transformation and lookup selectors from a merging specification.</summary>
/// <param name="BaseTableSelectors">The four packed table IDs, or -1 if absent.</param>
/// <param name="HasHalfOutput">Whether the samples represent IEEE binary16.</param>
/// <param name="ClampHalfOutput">Whether out-of-range half values are clipped.</param>
internal readonly record struct JpegXtColorSpecification(int BaseTableSelectors, bool HasHalfOutput, bool ClampHalfOutput)
{
    /// <summary>The byte precision of the JPEG XT legacy layer.</summary>
    private const int BytePrecision = 8;

    /// <summary>The number of unassociated colour components in an RGB frame.</summary>
    private const int RedGreenBlueComponents = 3;

    /// <summary>Clamps ordinary eight-bit outputs.</summary>
    private const byte ClampedByte = 0x02;

    /// <summary>Converts to binary16 with eight additional range bits.</summary>
    private const byte HalfOutput = 0x84;

    /// <summary>Converts to binary16 and clamps non-finite values.</summary>
    private const byte ClampedHalf = 0x86;

    /// <summary>Selects the identity colour transform.</summary>
    private const byte IdentityTransform = 0x10;

    /// <summary>Selects the YCbCr colour transform.</summary>
    private const byte LumaChromaTransform = 0x20;

    /// <summary>Reads the colour merging specification and verifies the applicable JPEG coding.</summary>
    /// <param name="source">The SPEC box data.</param>
    /// <param name="header">The legacy JPEG frame header.</param>
    /// <param name="cancellationToken">Cancels subbox parsing.</param>
    /// <returns>The supported decoding parameters.</returns>
    /// <exception cref="NotSupportedException">The base JPEG sample depth or component count is not supported.</exception>
    internal static JpegXtColorSpecification Read(ReadOnlySpan<byte> source, in JpegHeader header, CancellationToken cancellationToken)
    {
        if (header.Precision != BytePrecision || header.Components is not (1 or RedGreenBlueComponents))
        {
            throw new NotSupportedException("Only eight-bit grayscale and RGB JPEG XT base images are supported.");
        }

        var selectors = -1;
        var output = -1;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = JpegXtSubBoxes.Read(ref source, out var type);
            switch (type)
            {
                case JpegXtBoxType.BasePointTables:
                {
                    selectors = ReadSelectors(bytes, selectors);
                    break;
                }

                case JpegXtBoxType.OutputConversion:
                {
                    output = ReadOutput(bytes, output);
                    break;
                }

                default:
                {
                    ValidateBaseTransform(type, bytes, header.Color);
                    break;
                }
            }
        }

        return new(selectors, output is HalfOutput or ClampedHalf, output == ClampedHalf);
    }

    /// <summary>Reads the output settings for identity byte output or direct binary16 conversion.</summary>
    /// <param name="source">The output conversion box.</param>
    /// <param name="previous">The previous output settings, or -1.</param>
    /// <returns>The output conversion flags.</returns>
    /// <exception cref="NotSupportedException">The output conversion is repeated or not supported.</exception>
    private static int ReadOutput(ReadOnlySpan<byte> source, int previous)
    {
        if (previous >= 0 || source is not [0 or ClampedByte or HalfOutput or ClampedHalf, 0, 0])
        {
            throw new NotSupportedException("The JPEG XT colour output conversion is not supported.");
        }

        return source[0];
    }

    /// <summary>Reads one set of base table selectors.</summary>
    /// <param name="source">The packed lookup indices.</param>
    /// <param name="previous">The previous selectors, or -1.</param>
    /// <returns>The base table selectors.</returns>
    /// <exception cref="InvalidDataException">The selectors are missing or repeated.</exception>
    private static int ReadSelectors(ReadOnlySpan<byte> source, int previous)
    {
        if (previous >= 0 || source.Length != sizeof(ushort))
        {
            throw new InvalidDataException("Invalid JPEG XT base tone table selection.");
        }

        return BinaryPrimitives.ReadUInt16BigEndian(source);
    }

    /// <summary>Rejects changes to the base colour transform and discrete cosine transform that the JPEG decoder cannot apply.</summary>
    /// <param name="type">The specification subbox type.</param>
    /// <param name="source">The specification subbox payload.</param>
    /// <param name="color">The legacy JPEG colour encoding.</param>
    /// <exception cref="NotSupportedException">The subbox changes a transform the decoder cannot apply.</exception>
    private static void ValidateBaseTransform(JpegXtBoxType type, ReadOnlySpan<byte> source, JpegColor color)
    {
        var valid = type switch
        {
            JpegXtBoxType.BaseTransform => MatchesLegacyColor(source, color),
            JpegXtBoxType.BaseDiscreteCosineTransform or JpegXtBoxType.RefinementSpecification => source is [0],
            _ => false,
        };
        if (!valid)
        {
            throw new NotSupportedException("The JPEG XT colour transformation is not supported.");
        }
    }

    /// <summary>Checks that the explicit base transform matches the JPEG colour interpretation.</summary>
    /// <param name="source">The base transform box.</param>
    /// <param name="color">The colour encoding read from the legacy JPEG.</param>
    /// <returns>Whether the existing JPEG path applies the required transform.</returns>
    private static bool MatchesLegacyColor(ReadOnlySpan<byte> source, JpegColor color)
    {
        var expected = color switch
        {
            JpegColor.LumaChroma => LumaChromaTransform,
            JpegColor.RedGreenBlue => IdentityTransform,
            _ => -1,
        };
        return source.Length == 1 && source[0] == expected;
    }
}
