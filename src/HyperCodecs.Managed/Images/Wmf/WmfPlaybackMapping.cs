// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Wmf;

/// <summary>Applies WMF mapping and viewport records.</summary>
internal static class WmfPlaybackMapping
{
    /// <summary>Uses positive device axes at the default scale.</summary>
    private const ushort Text = 1;

    /// <summary>Uses the same scale along both axes.</summary>
    private const ushort Isotropic = 7;

    /// <summary>Uses independently scalable axes.</summary>
    private const ushort Anisotropic = 8;

    /// <summary>Consumes records that change the logical or device mapping.</summary>
    /// <param name="type">The identified record type.</param>
    /// <param name="data">The record payload.</param>
    /// <param name="context">The active playback state.</param>
    /// <returns>Whether the record was recognized and applied.</returns>
    internal static bool TryApply(WmfRecordType type, ReadOnlySpan<byte> data, ref WmfContext context)
    {
        var mapping = context.Mapping;
        switch (type)
        {
            case WmfRecordType.SetMapMode:
            {
                mapping = mapping with { Isotropic = IsIsotropic(WmfParameters.ReadWord(data)) };
                break;
            }

            case WmfRecordType.SetWindowOrigin:
            {
                mapping = mapping with { WindowOrigin = WmfParameters.ReadReversedPoint(data) };
                break;
            }

            case WmfRecordType.SetWindowExtent:
            {
                mapping = mapping with { WindowExtent = ReadExtent(data) };
                break;
            }

            case WmfRecordType.SetViewportOrigin:
            {
                mapping = mapping with { ViewportOrigin = WmfParameters.ReadReversedPoint(data) };
                break;
            }

            case WmfRecordType.SetViewportExtent:
            {
                mapping = mapping with { ViewportExtent = ReadExtent(data) };
                break;
            }

            case WmfRecordType.OffsetWindowOrigin:
            {
                mapping = mapping with { WindowOrigin = WmfMapping.Offset(mapping.WindowOrigin, WmfParameters.ReadReversedPoint(data)) };
                break;
            }

            case WmfRecordType.OffsetViewportOrigin:
            {
                mapping = mapping with { ViewportOrigin = WmfMapping.Offset(mapping.ViewportOrigin, WmfParameters.ReadReversedPoint(data)) };
                break;
            }

            default:
            {
                return false;
            }
        }

        context = context with { Mapping = mapping };
        return true;
    }

    /// <summary>Distinguishes supported isotropic mapping from other supported modes.</summary>
    /// <param name="mode">The mode operand.</param>
    /// <returns>Whether the axes must use the same scale.</returns>
    /// <exception cref="NotSupportedException">The mode uses unsupported fixed physical units.</exception>
    private static bool IsIsotropic(ushort mode) => mode switch
    {
        Text or Anisotropic => false,
        Isotropic => true,
        _ => throw new NotSupportedException("The WMF mapping mode is not supported."),
    };

    /// <summary>Reads an extent with nonzero values in both axes.</summary>
    /// <param name="data">The extent operands.</param>
    /// <returns>The signed extents.</returns>
    /// <exception cref="InvalidDataException">At least one extent is zero.</exception>
    private static WmfPoint ReadExtent(ReadOnlySpan<byte> data)
    {
        var extent = WmfParameters.ReadReversedPoint(data);
        if (extent.X == 0 || extent.Y == 0)
        {
            throw new InvalidDataException("A WMF mapping extent is zero.");
        }

        return extent;
    }
}
