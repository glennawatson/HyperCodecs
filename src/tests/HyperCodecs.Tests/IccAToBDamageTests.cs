// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Damages one field of a valid ICC v4 AToB tag at a time and checks that it is rejected.</summary>
public sealed class IccAToBDamageTests
{
    /// <summary>The position of the B curve offset field.</summary>
    private const int BField = 0;

    /// <summary>The position of the matrix offset field.</summary>
    private const int MatrixField = 1;

    /// <summary>The position of the M curve offset field.</summary>
    private const int MatrixCurvesField = 2;

    /// <summary>The position of the colour lookup table offset field.</summary>
    private const int GridField = 3;

    /// <summary>The position of the A curve offset field.</summary>
    private const int DeviceCurvesField = 4;

    /// <summary>The offset of the first reserved word.</summary>
    private const int ReservedWord = 4;

    /// <summary>The offset of the input channel count.</summary>
    private const int InputCount = 8;

    /// <summary>The offset of the output channel count.</summary>
    private const int OutputCount = 9;

    /// <summary>The offset of the second reserved field.</summary>
    private const int ReservedPair = 10;

    /// <summary>The offset of the grid precision byte inside the grid element.</summary>
    private const int GridPrecision = 16;

    /// <summary>The offset of the grid's reserved bytes.</summary>
    private const int GridReserved = 17;

    /// <summary>The number of bytes in the grid element header.</summary>
    private const int GridHeader = 20;

    /// <summary>The offset of the tag size in the profile's directory entry.</summary>
    private const int TagSizeField = 140;

    /// <summary>The length of the matrix element.</summary>
    private const int MatrixLength = 48;

    /// <summary>The offset of the second grid dimension, which lies beyond the four active axes.</summary>
    private const int InactiveDimension = 5;

    /// <summary>The length of the first sampled M curve.</summary>
    private const int SampledCurveLength = 18;

    /// <summary>The length of an identity curve.</summary>
    private const int IdentityLength = 12;

    /// <summary>The edits that make the tag invalid.</summary>
    private static readonly Dictionary<string, Action<byte[]>> InvalidEdits = new(StringComparer.Ordinal)
    {
        ["tag-short"] = static profile => BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(TagSizeField), 0x10),
        ["inputs"] = static profile => profile[IccLookupTestInput.TagOffset + InputCount] = 0x03,
        ["outputs"] = static profile => profile[IccLookupTestInput.TagOffset + OutputCount] = 0x04,
        ["reserved-word"] = static profile => profile[IccLookupTestInput.TagOffset + ReservedWord] = 1,
        ["reserved-pair"] = static profile => profile[IccLookupTestInput.TagOffset + ReservedPair] = 1,
        ["no-b-curves"] = static profile => Write(profile, BField, 0),
        ["grid-without-a"] = static profile => Write(profile, DeviceCurvesField, 0),
        ["matrix-without-m"] = static profile => Write(profile, MatrixCurvesField, 0),
        ["matrix-shares-m"] = static profile => Write(profile, MatrixField, Read(profile, MatrixCurvesField)),
        ["matrix-shares-b"] = static profile => Write(profile, MatrixField, Read(profile, BField)),
        ["grid-shares-b"] = static profile => Write(profile, GridField, Read(profile, BField)),
        ["grid-shares-m"] = static profile => Write(profile, GridField, Read(profile, MatrixCurvesField)),
        ["grid-shares-a"] = static profile => Write(profile, GridField, Read(profile, DeviceCurvesField)),
        ["matrix-equals-grid"] = static profile => Write(profile, GridField, Read(profile, MatrixField)),
        ["matrix-truncated"] = static profile => Write(profile, MatrixField, Read(profile, MatrixCurvesField) - sizeof(uint)),
        ["curve-padding"] = static profile => profile[IccLookupTestInput.TagOffset + Read(profile, MatrixCurvesField) + IdentityLength + SampledCurveLength] = 1,
        ["grid-precision"] = static profile => profile[IccLookupTestInput.TagOffset + Read(profile, GridField) + GridPrecision] = 0x03,
        ["grid-inactive-dimension"] = static profile => profile[IccLookupTestInput.TagOffset + Read(profile, GridField) + InactiveDimension] = 1,
        ["grid-reserved"] = static profile => profile[IccLookupTestInput.TagOffset + Read(profile, GridField) + GridReserved] = 1,
        ["grid-one-point"] = static profile => profile[IccLookupTestInput.TagOffset + Read(profile, GridField)] = 1,
        ["grid-too-large"] = static profile => profile[IccLookupTestInput.TagOffset + Read(profile, GridField) + 1] = byte.MaxValue,
        ["grid-short"] = static profile => Write(profile, DeviceCurvesField, Read(profile, GridField) + GridPrecision),
    };

    /// <summary>The unsupported-profile edits.</summary>
    private static readonly Dictionary<string, Action<byte[]>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["device-space"] = static profile => "ZZZZ"u8.CopyTo(profile.AsSpan(0x10)),
        ["connection-space"] = static profile => "RGB "u8.CopyTo(profile.AsSpan(0x14)),
    };

    /// <summary>Gets the invalid edit names.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidEdits.Keys;

    /// <summary>Gets the unsupported edit names.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Rejects a damaged AToB tag.</summary>
    /// <param name="name">The edit name.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task Read_DamagedTag_Throws(string name, CancellationToken token)
    {
        var profile = IccAToBTestInput.Create(wide: false, matrix: true, lab: false);
        InvalidEdits[name](profile);
        await Assert.That(() => IccLookupTransform.Read(IccProfile.Read(profile, token), token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a curve whose padding cannot fit before the end of the tag.</summary>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_CurvePaddingBeyondTag_Throws(CancellationToken token)
    {
        var profile = IccAToBTestInput.Create(wide: false, matrix: false, lab: false);
        var tag = profile.AsSpan(IccLookupTestInput.TagOffset);
        var curves = Read(profile, DeviceCurvesField);
        tag[curves..(curves + sizeof(uint))].Clear();
        "curv"u8.CopyTo(tag[curves..]);
        BinaryPrimitives.WriteUInt32BigEndian(tag[(curves + InputCount)..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(TagSizeField), (uint)(curves + GridHeader - sizeof(uint) - 1));
        await Assert.That(() => IccLookupTransform.Read(IccProfile.Read(profile, token), token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects profiles whose device or connection space cannot be converted.</summary>
    /// <param name="name">The edit name.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task Read_UnsupportedSpaces_Throws(string name, CancellationToken token)
    {
        var profile = IccAToBTestInput.Create(wide: false, matrix: true, lab: false);
        UnsupportedEdits[name](profile);
        await Assert.That(() => IccLookupTransform.Read(IccProfile.Read(profile, token), token)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a source that ends with a partial device pixel.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformToRedGreenBlue_PartialPixel_Throws(CancellationToken token) =>
        await Assert.That(() => ConvertPartialPixel(token)).Throws<ArgumentException>();

    /// <summary>Converts an empty row without touching the destination.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformToRedGreenBlue_EmptyRow_WritesNothing(CancellationToken token)
    {
        var transform = IccLookupTransform.Read(IccProfile.Read(IccAToBTestInput.Create(wide: false, matrix: true, lab: false), token), token);
        var destination = new byte[IccLookupTestInput.Outputs];
        transform.TransformToRedGreenBlue([], destination, token);
        await Assert.That(destination.AsSpan().IndexOfAnyExcept((byte)0)).IsEqualTo(-1);
    }

    /// <summary>Converts a long row through a tag that has no colour lookup table.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task TransformToRedGreenBlue_LongRowWithoutGrid_MatchesSinglePixels(CancellationToken token)
    {
        const int Count = 600;
        const int Step = 0x07;
        var source = new byte[Count * IccLookupTestInput.Outputs];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (byte)(index * Step);
        }

        var transform = IccLookupTransform.Read(IccProfile.Read(IccAToBTestInput.CreateRedGreenBlue(matrix: true), token), token);
        var row = new byte[source.Length];
        transform.TransformToRedGreenBlue(source, row, token);
        var single = new byte[source.Length];
        for (var pixel = 0; pixel < Count; pixel++)
        {
            const int Width = IccLookupTestInput.Outputs;
            transform.TransformToRedGreenBlue(source.AsSpan(pixel * Width, Width), single.AsSpan(pixel * Width, Width), token);
        }

        await Assert.That(row.AsSpan().SequenceEqual(single)).IsTrue();
    }

    /// <summary>Rejects use of an uninitialized transform.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ToXyz_DefaultTransform_Throws() =>
        await Assert.That(static () => default(IccLookupTransform).ToXyz([0, 0, 0], CancellationToken.None)).Throws<InvalidOperationException>();

    /// <summary>Converts a source whose last pixel is incomplete.</summary>
    /// <param name="token">Cancels conversion.</param>
    private static void ConvertPartialPixel(CancellationToken token)
    {
        var transform = IccLookupTransform.Read(IccProfile.Read(IccAToBTestInput.Create(wide: false, matrix: true, lab: false), token), token);
        transform.TransformToRedGreenBlue(new byte[IccLookupTestInput.Channels + 1], new byte[IccLookupTestInput.Outputs * 0x04], token);
    }

    /// <summary>Reads a stage offset field of the tag.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="field">The stage field index.</param>
    /// <returns>The offset.</returns>
    private static int Read(byte[] profile, int field) =>
        BinaryPrimitives.ReadInt32BigEndian(profile.AsSpan(IccLookupTestInput.TagOffset + IccAToBTestInput.StageFields[field]));

    /// <summary>Writes a stage offset field of the tag.</summary>
    /// <param name="profile">The profile bytes.</param>
    /// <param name="field">The stage field index.</param>
    /// <param name="value">The offset.</param>
    private static void Write(byte[] profile, int field, int value) =>
        BinaryPrimitives.WriteInt32BigEndian(profile.AsSpan(IccLookupTestInput.TagOffset + IccAToBTestInput.StageFields[field]), value);
}
