// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Edits the header cards of the binary table in a tiled FITS file.</summary>
internal static class FitsCardEditor
{
    /// <summary>The width of a keyword field.</summary>
    private const int KeywordWidth = 8;

    /// <summary>Edits the header cards of the binary table in a file.</summary>
    /// <param name="file">The file with an empty primary unit and one table.</param>
    /// <param name="edit">The change to the cards.</param>
    /// <returns>The edited file.</returns>
    internal static byte[] Edit(byte[] file, Action<List<string>> edit) => Edit(file, edit, static data => data);

    /// <summary>Edits the header cards and the data of the binary table in a file.</summary>
    /// <param name="file">The file with an empty primary unit and one table.</param>
    /// <param name="edit">The change to the cards, made before the data is changed.</param>
    /// <param name="editData">Replaces the table data, which holds the rows and the heap.</param>
    /// <returns>The edited file.</returns>
    internal static byte[] Edit(byte[] file, Action<List<string>> edit, Func<byte[], byte[]> editData)
    {
        var tableStart = HeaderEnd(file, 0);
        var dataStart = HeaderEnd(file, tableStart);
        var cards = new List<string>();
        for (var offset = tableStart; offset < dataStart; offset += FitsTestFiles.Card)
        {
            var card = Encoding.ASCII.GetString(file, offset, FitsTestFiles.Card);
            if (card.StartsWith("END     ", StringComparison.Ordinal))
            {
                break;
            }

            cards.Add(card);
        }

        edit(cards);
        var header = new byte[((((cards.Count + 1) * FitsTestFiles.Card) / FitsTestFiles.Block) + 1) * FitsTestFiles.Block];
        header.AsSpan().Fill((byte)' ');
        for (var index = 0; index < cards.Count; index++)
        {
            _ = Encoding.ASCII.GetBytes(cards[index], header.AsSpan(index * FitsTestFiles.Card, FitsTestFiles.Card));
        }

        "END"u8.CopyTo(header.AsSpan(cards.Count * FitsTestFiles.Card));
        return [.. file.AsSpan(0, tableStart), .. header, .. editData(file[dataStart..])];
    }

    /// <summary>Reads the integer value of a card.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="keyword">The keyword.</param>
    /// <returns>The value.</returns>
    internal static long Integer(List<string> cards, string keyword) =>
        long.Parse(cards[Find(cards, keyword)][(KeywordWidth + sizeof(ushort))..].Split('/')[0].Trim(), CultureInfo.InvariantCulture);

    /// <summary>Replaces a card, or adds it when absent.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="keyword">The keyword.</param>
    /// <param name="value">The value text.</param>
    internal static void Set(List<string> cards, string keyword, string value)
    {
        var card = $"{keyword.PadRight(KeywordWidth)}= {value}".PadRight(FitsTestFiles.Card);
        var index = Find(cards, keyword);
        if (index < 0)
        {
            cards.Add(card);
        }
        else
        {
            cards[index] = card;
        }
    }

    /// <summary>Removes a card when present.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="keyword">The keyword.</param>
    internal static void Remove(List<string> cards, string keyword)
    {
        var index = Find(cards, keyword);
        if (index >= 0)
        {
            cards.RemoveAt(index);
        }
    }

    /// <summary>Adds a column to the table description and widens its rows.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="index">The one-based column number, which must be the next free number.</param>
    /// <param name="name">The column name, or null to leave it unnamed.</param>
    /// <param name="form">The column format.</param>
    /// <param name="bytes">The bytes the column adds to each row.</param>
    internal static void AddColumn(List<string> cards, int index, string? name, string form, int bytes)
    {
        Set(cards, "TFIELDS", index.ToString(CultureInfo.InvariantCulture));
        if (name is not null)
        {
            Set(cards, $"TTYPE{index}", $"'{name}'");
        }

        Set(cards, $"TFORM{index}", $"'{form}'");
        Set(cards, "NAXIS1", (Integer(cards, "NAXIS1") + bytes).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Finds the end of the padded header that starts at an offset.</summary>
    /// <param name="file">The file.</param>
    /// <param name="start">The header start.</param>
    /// <returns>The offset of the first byte after the header blocks.</returns>
    internal static int HeaderEnd(byte[] file, int start)
    {
        var offset = start;
        while (!file.AsSpan(offset, KeywordWidth).SequenceEqual("END     "u8))
        {
            offset += FitsTestFiles.Card;
        }

        return start + ((((offset - start) / FitsTestFiles.Block) + 1) * FitsTestFiles.Block);
    }

    /// <summary>Finds a card by keyword.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="keyword">The keyword.</param>
    /// <returns>The index, or -1.</returns>
    private static int Find(List<string> cards, string keyword) =>
        cards.FindIndex(card => card.StartsWith(keyword.PadRight(KeywordWidth), StringComparison.Ordinal));
}
