// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Validates and writes reverse point transforms for samples in the SIZ range.</summary>
internal static class Jpeg2000NonlinearEncoding
{
    /// <summary>The scope of the main codestream header.</summary>
    internal const int MainHeader = -1;

    /// <summary>The shift from the source index to the component selector in the sort key.</summary>
    private const int ComponentShift = Jpeg2000NonlinearEncodingScope.ComponentShift;

    /// <summary>The shift from the source index to the tile scope in the sort key.</summary>
    private const int ScopeShift = ComponentShift + Jpeg2000SamplePrecision.WordBits;

    /// <summary>The width of the marker code and length fields.</summary>
    private const int SegmentPrefix = sizeof(ushort) + sizeof(ushort);

    /// <summary>Checks each segment and orders it by scope and component without copying the payloads.</summary>
    /// <param name="transforms">The caller's point transforms.</param>
    /// <param name="order">The workspace for one sort key per transform.</param>
    /// <param name="tiles">The tile count in SIZ.</param>
    /// <param name="components">The component count in SIZ.</param>
    /// <param name="token">Cancels validation.</param>
    /// <exception cref="ArgumentException">A transform is malformed or repeated in the same scope.</exception>
    internal static void Index(ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms, Span<ulong> order, int tiles, int components, CancellationToken token)
    {
        for (var index = 0; index < transforms.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            ref readonly var transform = ref transforms[index];
            ArgumentOutOfRangeException.ThrowIfLessThan(transform.TileIndex, MainHeader, nameof(transforms));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(transform.TileIndex, tiles, nameof(transforms));
            var component = ValidatePayload(transform.Payload.Span, token);
            if (component != Jpeg2000NonlinearityMarker.AllComponents)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((int)component, components, nameof(transforms));
            }

            order[index] = ((ulong)(transform.TileIndex + 1) << ScopeShift) | ((ulong)component << ComponentShift) | (uint)index;
        }

        if (order.Length > 1)
        {
            // Use a static comparison so sorting does not allocate a comparison delegate for each image.
            order.Sort(static (left, right) => left.CompareTo(right));
        }

        for (var index = 1; index < order.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (order[index - 1] >> ComponentShift == order[index] >> ComponentShift)
            {
                throw new ArgumentException("A JPEG 2000 nonlinear transform is repeated in the same header.", nameof(transforms));
            }
        }
    }

    /// <summary>Advances past the transforms in one header.</summary>
    /// <param name="order">The remaining transforms in scope order.</param>
    /// <param name="scope">The main header or tile index.</param>
    /// <returns>The number of transforms beginning at the current position for this header.</returns>
    internal static int CountScope(ReadOnlySpan<ulong> order, int scope)
    {
        var count = 0;
        while (count < order.Length && GetScope(order[count]) == scope)
        {
            count++;
        }

        return count;
    }

    /// <summary>Resolves each component's output precision across the active tile scopes.</summary>
    /// <param name="transforms">The validated transforms indexed by their original location.</param>
    /// <param name="order">The ordered transform keys.</param>
    /// <param name="coded">The component planes with SIZ precision.</param>
    /// <param name="rendered">The component planes with post-transform precision.</param>
    /// <param name="tiles">The number of tiles in the codestream.</param>
    /// <param name="token">Cancels checking the resolved transforms.</param>
    internal static void Describe(
        ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms,
        ReadOnlySpan<ulong> order,
        ReadOnlySpan<Jpeg2000ComponentPlane> coded,
        Span<Jpeg2000ComponentPlane> rendered,
        int tiles,
        CancellationToken token)
    {
        var mainCount = CountScope(order, MainHeader);
        var main = order[..mainCount];
        var pending = order[mainCount..];
        var explicitTiles = 0;
        for (var component = 0; component < coded.Length; component++)
        {
            rendered[component] = coded[component] with { Precision = default };
        }

        while (!pending.IsEmpty)
        {
            var count = CountScope(pending, GetScope(pending[0]));
            MergeScope(transforms, main, pending[..count], coded, rendered, token);
            pending = pending[count..];
            explicitTiles++;
        }

        if (explicitTiles < tiles)
        {
            MergeScope(transforms, main, default, coded, rendered, token);
        }
    }

    /// <summary>Returns the combined wire length of a scope's marker segments.</summary>
    /// <param name="transforms">The declared marker payloads.</param>
    /// <param name="order">The keys for the markers in this scope.</param>
    /// <returns>The number of bytes added to the header.</returns>
    internal static uint Measure(ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms, ReadOnlySpan<ulong> order)
    {
        var length = 0U;
        foreach (var key in order)
        {
            length += (uint)(SegmentPrefix + transforms[(int)key].Payload.Length);
        }

        return length;
    }

    /// <summary>Writes the validated NLT markers in one scope.</summary>
    /// <param name="destination">The codestream writer.</param>
    /// <param name="transforms">The declared marker payloads.</param>
    /// <param name="order">The keys for the markers in this scope.</param>
    /// <param name="token">Cancels writing a header with many transforms.</param>
    internal static void Write(IBufferWriter<byte> destination, ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms, ReadOnlySpan<ulong> order, CancellationToken token)
    {
        foreach (var key in order)
        {
            token.ThrowIfCancellationRequested();
            var payload = transforms[(int)key].Payload.Span;
            var length = SegmentPrefix + payload.Length;
            var segment = destination.GetSpan(length);
            BinaryPrimitives.WriteUInt16BigEndian(segment, Jpeg2000NonlinearityMarker.Code);
            BinaryPrimitives.WriteUInt16BigEndian(segment[sizeof(ushort)..], (ushort)(sizeof(ushort) + payload.Length));
            payload.CopyTo(segment[SegmentPrefix..]);
            destination.Advance(length);
        }
    }

    /// <summary>Validates a marker body using the same wire rules as the decoder.</summary>
    /// <param name="payload">The marker body without its code or length.</param>
    /// <param name="token">Cancels validating lookup table entries.</param>
    /// <returns>The targeted component or the all-component selector.</returns>
    /// <exception cref="ArgumentException">The body does not define a valid transform.</exception>
    private static ushort ValidatePayload(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        try
        {
            _ = Jpeg2000NonlinearityMarker.Read(payload, token);
            return Jpeg2000NonlinearityMarker.GetComponent(payload);
        }
        catch (InvalidDataException error)
        {
            throw new ArgumentException(error.Message, nameof(payload), error);
        }
    }

    /// <summary>Combines the output ranges of one header scope with the already visited scopes.</summary>
    /// <param name="transforms">The declared marker payloads.</param>
    /// <param name="main">The sorted main header transforms.</param>
    /// <param name="tile">The sorted tile header transforms, or empty for an inherited tile.</param>
    /// <param name="coded">The SIZ component descriptors.</param>
    /// <param name="rendered">The component descriptors to update.</param>
    /// <param name="token">Cancels resolving component ranges.</param>
    private static void MergeScope(
        ReadOnlySpan<Jpeg2000NonlinearTransformSegment> transforms,
        ReadOnlySpan<ulong> main,
        ReadOnlySpan<ulong> tile,
        ReadOnlySpan<Jpeg2000ComponentPlane> coded,
        Span<Jpeg2000ComponentPlane> rendered,
        CancellationToken token)
    {
        var scope = new Jpeg2000NonlinearEncodingScope(transforms, main, tile);
        for (var component = 0; component < coded.Length; component++)
        {
            token.ThrowIfCancellationRequested();
            var transform = scope.Take(component);
            var precision = ResolvePrecision(transform, coded[component].Precision);
            rendered[component] = rendered[component] with { Precision = Jpeg2000NonlinearPlanes.Cover(rendered[component].Precision, precision) };
        }
    }

    /// <summary>Checks the transform's compatibility with the coded component range.</summary>
    /// <param name="transform">The effective transform.</param>
    /// <param name="precision">The SIZ component precision.</param>
    /// <returns>The range after reversing the point transform.</returns>
    /// <exception cref="ArgumentException">The transform does not accept the declared precision.</exception>
    private static Jpeg2000SamplePrecision ResolvePrecision(Jpeg2000NonlinearityMarker transform, Jpeg2000SamplePrecision precision)
    {
        try
        {
            return transform.GetOutputPrecision(precision);
        }
        catch (InvalidDataException error)
        {
            throw new ArgumentException(error.Message, nameof(precision), error);
        }
    }

    /// <summary>Gets the header scope encoded in a sort key.</summary>
    /// <param name="key">The ordered transform key.</param>
    /// <returns>The tile index, or the main header scope.</returns>
    private static int GetScope(ulong key) => (int)(key >> ScopeShift) - 1;
}
