// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Fits;

namespace HyperCodecs.Tests;

/// <summary>Checks FITS header validation with malformed and unusual cards.</summary>
public sealed class FitsHeaderStructureTests
{
    /// <summary>The primary header declaration.</summary>
    private const string Simple = "SIMPLE  =                    T";

    /// <summary>The 8-bit sample declaration.</summary>
    private const string Bitpix8 = "BITPIX  =                    8";

    /// <summary>The 16-bit sample declaration.</summary>
    private const string Bitpix16 = "BITPIX  =                   16";

    /// <summary>The empty array declaration.</summary>
    private const string NoAxes = "NAXIS   =                    0";

    /// <summary>The one-axis declaration.</summary>
    private const string OneAxis = "NAXIS   =                    1";

    /// <summary>The two-axis declaration.</summary>
    private const string TwoAxes = "NAXIS   =                    2";

    /// <summary>The width declaration.</summary>
    private const string Width2 = "NAXIS1  =                    2";

    /// <summary>The height declaration.</summary>
    private const string Height2 = "NAXIS2  =                    2";

    /// <summary>The extension parameter count declaration.</summary>
    private const string NoParameters = "PCOUNT  =                    0";

    /// <summary>The extension group count declaration.</summary>
    private const string OneGroup = "GCOUNT  =                    1";

    /// <summary>The image extension declaration.</summary>
    private const string ImageExtension = "XTENSION= 'IMAGE   '";

    /// <summary>The table extension declaration.</summary>
    private const string TableExtension = "XTENSION= 'BINTABLE'";

    /// <summary>The compressed image flag.</summary>
    private const string ZImage = "ZIMAGE  =                    T";

    /// <summary>The first axis of a one-byte table.</summary>
    private const string Width1 = "NAXIS1  =                    1";

    /// <summary>The second axis of a one-row table.</summary>
    private const string Height1 = "NAXIS2  =                    1";

    /// <summary>The random groups flag.</summary>
    private const string RandomGroups = "GROUPS  =                    T";

    /// <summary>The cards in the header of the sample image, including END.</summary>
    private const int HeaderCards = 6;

    /// <summary>The size of the data of a four-byte image.</summary>
    private const int ImageBytes = 4;

    /// <summary>The cases that the reader must reject, keyed by name.</summary>
    private static readonly Dictionary<string, (byte[] File, int Start)> InvalidCases = BuildInvalid();

    /// <summary>The cases that the reader must accept, keyed by name.</summary>
    private static readonly Dictionary<string, (byte[] File, int Start)> ValidCases = BuildValid();

    /// <summary>Gets the names of the invalid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidCases.Keys;

    /// <summary>Gets the names of the valid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> ValidNames() => ValidCases.Keys;

    /// <summary>Rejects headers that break a FITS rule.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task Read_InvalidHeader_Throws(string name, CancellationToken cancellationToken)
    {
        var (file, start) = InvalidCases[name];
        await Assert.That(() => FitsHeader.Read(file, start, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts unusual but legal headers.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(ValidNames))]
    public async Task Read_UnusualHeader_IsAccepted(string name, CancellationToken cancellationToken)
    {
        var (file, start) = ValidCases[name];
        var unit = FitsHeader.Read(file, start, cancellationToken);
        await Assert.That(unit.NextOffset).IsEqualTo(file.Length);
    }

    /// <summary>Builds the invalid cases.</summary>
    /// <returns>The cases.</returns>
    private static Dictionary<string, (byte[] File, int Start)> BuildInvalid()
    {
        var cases = new Dictionary<string, (byte[] File, int Start)>(StringComparer.Ordinal);
        var primary = Primary();
        void Add(string name, params string[] cards) => cases[name] = (Unit([], cards), 0);
        void AddExtension(string name, byte[] data, params string[] cards) => cases[name] = ([.. primary, .. Unit(data, cards)], primary.Length);

        Add("naxis-negative", Simple, Bitpix8, "NAXIS   =                   -1");
        Add("naxis-huge", Simple, Bitpix8, "NAXIS   =                 1000");
        Add("no-simple", Bitpix8, NoAxes);
        Add("simple-false", "SIMPLE  =                    F", Bitpix8, NoAxes);
        Add("simple-garbage", "SIMPLE  =                    X", Bitpix8, NoAxes);
        Add("simple-no-indicator", "SIMPLE   T", Bitpix8, NoAxes);
        Add("xtension-in-primary", ImageExtension, Bitpix8, NoAxes, NoParameters, OneGroup);
        Add("bitpix-text", Simple, "BITPIX  =                  abc", NoAxes);
        Add("bitpix-unknown", Simple, "BITPIX  =                    7", NoAxes);
        Add("bitpix-missing", Simple, NoAxes, Bitpix8);
        Add("axis-out-of-order", Simple, Bitpix8, TwoAxes, Height2, Width2);
        Add("axis-negative", Simple, Bitpix8, OneAxis, "NAXIS1  =                   -1");
        Add("axis-leading-zero", Simple, Bitpix8, OneAxis, "NAXIS01 =                    2");
        Add("axis-letters", Simple, Bitpix8, OneAxis, "NAXISX  =                    2");
        Add("axis-wrong-name", Simple, Bitpix8, OneAxis, "NAXES1  =                    2");
        Add("axis-no-number", Simple, Bitpix8, OneAxis, "NAXIS   =                    2");
        Add("not-printable", Simple, Bitpix8, NoAxes, "COMMENT \u0001");
        Add("pcount-negative", Simple, Bitpix8, NoAxes, "PCOUNT  =                   -1");
        Add("gcount-zero", Simple, Bitpix8, NoAxes, "GCOUNT  =                    0");
        Add("blank-byte", Simple, Bitpix8, NoAxes, "BLANK   =                  300");
        Add("blank-short", Simple, Bitpix16, NoAxes, "BLANK   =                40000");
        Add("blank-int", Simple, "BITPIX  =                   32", NoAxes, "BLANK   =           3000000000");
        Add("blank-float", Simple, "BITPIX  =                  -32", NoAxes, "BLANK   =                    1");
        Add("blank-garbage", Simple, Bitpix8, NoAxes, "BLANK   =                  abc");
        Add("bscale-garbage", Simple, Bitpix8, NoAxes, "BSCALE  =                  abc");
        Add("bzero-garbage", Simple, Bitpix8, NoAxes, "BZERO   =                  abc");
        Add("end-with-value", Simple, Bitpix8, NoAxes, "END     = 5");
        Add("groups-garbage", Simple, Bitpix16, NoAxes, "GROUPS  =                    X");
        Add("pcount-garbage", Simple, Bitpix8, NoAxes, "PCOUNT  =                  abc");
        Add("random-groups-one-axis", Simple, Bitpix16, OneAxis, "NAXIS1  =                    0", RandomGroups);
        Add("random-groups-width", Simple, Bitpix16, TwoAxes, Width2, Height2, RandomGroups);
        Add("truncated-data", Simple, Bitpix8, OneAxis, "NAXIS1  =                  100");
        AddExtension("extension-pcount", [], ImageExtension, Bitpix8, NoAxes, "PCOUNT  =                    1", OneGroup);
        AddExtension("extension-gcount", [], ImageExtension, Bitpix8, NoAxes, NoParameters, "GCOUNT  =                    2");
        AddExtension("extension-no-pcount", [], ImageExtension, Bitpix8, NoAxes, OneGroup, NoParameters);
        AddExtension("extension-no-quote", [], "XTENSION= IMAGE", Bitpix8, NoAxes, NoParameters, OneGroup);
        AddExtension("extension-unterminated", [], "XTENSION= 'IMAGE", Bitpix8, NoAxes, NoParameters, OneGroup);
        AddExtension("extension-blank-value", [], "XTENSION= ", Bitpix8, NoAxes, NoParameters, OneGroup);
        AddExtension("extension-simple", [], Simple, Bitpix8, NoAxes, NoParameters, OneGroup);
        AddExtension("table-rank", new byte[1], TableExtension, Bitpix8, OneAxis, Width1, NoParameters, OneGroup, ZImage);
        AddExtension("table-type", new byte[1], [.. Table(Bitpix16, OneGroup, ZImage)]);
        AddExtension("table-groups", new byte[2], [.. Table(Bitpix8, "GCOUNT  =                    2", ZImage)]);
        AddExtension("table-zimage-garbage", new byte[1], [.. Table(Bitpix8, OneGroup, "ZIMAGE  =                    X")]);

        var image = Unit([0x00, 0x40, 0x80, 0xFF], [Simple, Bitpix8, TwoAxes, Width2, Height2]);
        var shortPadding = image.AsSpan(0, FitsTestFiles.Block + ImageBytes).ToArray();
        cases["padding-truncated"] = (shortPadding, 0);
        var dirtyPadding = (byte[])image.Clone();
        dirtyPadding[^1] = 1;
        cases["padding-not-zero"] = (dirtyPadding, 0);
        var dirtyHeader = (byte[])image.Clone();
        dirtyHeader[(FitsTestFiles.Card * HeaderCards) + 1] = (byte)'x';
        cases["header-padding-not-space"] = (dirtyHeader, 0);
        return cases;
    }

    /// <summary>Builds the valid cases.</summary>
    /// <returns>The cases.</returns>
    private static Dictionary<string, (byte[] File, int Start)> BuildValid()
    {
        var cases = new Dictionary<string, (byte[] File, int Start)>(StringComparer.Ordinal);
        var primary = Primary();
        static byte[] Image(string[] cards) => Unit([0x00, 0x40, 0x80, 0xFF], cards);
        void Add(string name, params string[] cards) => cases[name] = (Unit([], cards), 0);
        void AddExtension(string name, byte[] data, params string[] cards) => cases[name] = ([.. primary, .. Unit(data, cards)], primary.Length);

        Add("blank-byte", Simple, Bitpix8, NoAxes, "BLANK   =                  255");
        Add("blank-short", Simple, Bitpix16, NoAxes, "BLANK   =               -32768");
        Add("blank-int", Simple, "BITPIX  =                   32", NoAxes, "BLANK   =           -2147483648");
        Add("blank-long", Simple, "BITPIX  =                   64", NoAxes, "BLANK   =  9223372036854775807");
        Add("primary-counts", Simple, Bitpix8, NoAxes, NoParameters, OneGroup);
        cases["random-groups"] = (
            Unit(new byte[ImageBytes + sizeof(ushort)], [Simple, Bitpix16, TwoAxes, "NAXIS1  =                    0", Height2, RandomGroups, "PCOUNT  =                    1"]),
            0);
        cases["image-scaling"] = (
            Image([Simple, Bitpix8, TwoAxes, Width2, Height2, "BSCALE  =                  2.0", "BZERO   =                  1.5", "BLANK   =                    3", "COMMENT unrelated"]),
            0);
        AddExtension("extension-iue", [0x00, 0x40, 0x80, 0xFF], "XTENSION= 'IUEIMAGE'", Bitpix8, TwoAxes, Width2, Height2, NoParameters, OneGroup);
        AddExtension("extension-other", [], "XTENSION= 'FOO     '", Bitpix8, NoAxes, NoParameters, OneGroup, "BLANK   =                    3");
        AddExtension("extension-table", [0x00], [.. Table(Bitpix8, OneGroup, "TFIELDS =                    1")]);
        AddExtension("extension-tiled-table", [0x00], [.. Table(Bitpix8, OneGroup, ZImage)]);
        return cases;
    }

    /// <summary>Builds the cards of a one-byte binary table.</summary>
    /// <param name="bitpix">The sample declaration.</param>
    /// <param name="groups">The group count declaration.</param>
    /// <param name="tail">The cards after the group count.</param>
    /// <returns>The cards.</returns>
    private static string[] Table(string bitpix, string groups, params string[] tail) =>
        [TableExtension, bitpix, TwoAxes, Width1, Height1, NoParameters, groups, .. tail];

    /// <summary>Builds an empty primary header data unit with an extension flag.</summary>
    /// <returns>The padded unit.</returns>
    private static byte[] Primary() => Unit([], [Simple, Bitpix8, NoAxes, "EXTEND  =                    T"]);

    /// <summary>Builds a header data unit.</summary>
    /// <param name="data">The data bytes.</param>
    /// <param name="cards">The header cards before END.</param>
    /// <returns>The padded unit.</returns>
    private static byte[] Unit(byte[] data, string[] cards) => FitsTestFiles.HeaderDataUnit(data, cards);
}
