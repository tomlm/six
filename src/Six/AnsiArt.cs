using System.Globalization;
using System.Text;

/// <summary>
/// An ANSI art file (<c>.ans</c>) read into a grid of cells, to be drawn as text at its own size
/// rather than scaled like a picture.
/// </summary>
/// <remarks>
/// <para>The file is interpreted rather than written to the terminal as it is. Art made for an 80
/// column DOS screen leans on that screen: lines that wrap at column 80 with no newline, cursor
/// moves and code page 437. Passed straight through, a wider terminal unwraps it and a narrower one
/// wraps it twice, and nothing can be clipped to the window.</para>
/// <para>Classic art is code page 437 with a SAUCE record at the end giving its width; anything
/// that decodes as UTF-8 is read as UTF-8 instead, which is how art saved by a modern editor
/// arrives.</para>
/// </remarks>
sealed class AnsiArt
{
    /// <summary>A colour: -1 for the terminal's default, 0-255 for the palette, or 0x1RRGGBB.</summary>
    const int DefaultColor = -1;
    const int RgbFlag = 0x1000000;

    [Flags]
    public enum Attr : byte
    {
        None = 0,
        Bold = 1,
        Faint = 2,
        Italic = 4,
        Underline = 8,
        Blink = 16,
        Reverse = 32,
    }

    public readonly record struct Style(int Fg, int Bg, Attr Attrs)
    {
        public static readonly Style Default = new(DefaultColor, DefaultColor, Attr.None);
    }

    public struct Cell
    {
        public string? Text; // null: never written, drawn as a space
        public Style Style;
    }

    readonly List<Cell[]> _rows = new();

    /// <summary>The width the art was made for: the SAUCE width, else the widest line.</summary>
    public int Width { get; private set; }

    public int Height => _rows.Count;

    /// <summary>
    /// Classic DOS art: drawn light grey on black whatever the terminal's own colours are, with
    /// bold meaning a bright foreground, as it did on the screen it was made for.
    /// </summary>
    public bool IsDos { get; private set; }

    /// <summary>SAUCE's iCE colours flag: blink means a bright background instead.</summary>
    public bool IceColors { get; private set; }

    public IReadOnlyList<Cell[]> Rows => _rows;

    public static AnsiArt Load(string path) => Parse(File.ReadAllBytes(path));

    public static AnsiArt Parse(byte[] bytes)
    {
        var art = new AnsiArt();
        int length = bytes.Length;
        int? sauceWidth = null;

        // SAUCE: a 128 byte record at the very end, after an EOF (0x1A) that ends the art itself.
        if (length >= 128 && Encoding.ASCII.GetString(bytes, length - 128, 7) == "SAUCE00")
        {
            int sauce = length - 128;
            byte dataType = bytes[sauce + 94];
            byte fileType = bytes[sauce + 95];
            int tinfo1 = bytes[sauce + 96] | bytes[sauce + 97] << 8;
            byte flags = bytes[sauce + 105];

            // Character data (1), ASCII or ANSi (0, 1): TInfo1 is the width in columns.
            if (dataType == 1 && fileType is 0 or 1 && tinfo1 > 0)
                sauceWidth = tinfo1;
            art.IceColors = (flags & 1) != 0;

            int comments = bytes[sauce + 104];
            length = sauce - (comments > 0 ? 5 + 64 * comments : 0);
            length = Math.Max(0, length);
        }

        int eof = Array.IndexOf(bytes, (byte)0x1A, 0, length);
        if (eof >= 0)
            length = eof;

        string text;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, 0, length);
            art.IsDos = sauceWidth != null; // UTF-8 with SAUCE is still made for a DOS-like screen
        }
        catch (DecoderFallbackException)
        {
            text = DecodeCp437(bytes, length);
            art.IsDos = true;
        }

        int wrapAt = sauceWidth ?? (art.IsDos ? 80 : int.MaxValue);
        art.Interpret(text, wrapAt);
        art.Width = sauceWidth ?? art._rows.Select(LastWritten).DefaultIfEmpty(0).Max();
        return art;
    }

    static int LastWritten(Cell[] row)
    {
        for (int i = row.Length - 1; i >= 0; i--)
            if (row[i].Text != null)
                return i + 1;
        return 0;
    }

    /// <summary>Code page 437, the graphic glyphs included: control bytes other than the ones the art uses as controls are pictures too.</summary>
    static string DecodeCp437(byte[] bytes, int length)
    {
        var sb = new StringBuilder(length);
        for (int i = 0; i < length; i++)
        {
            byte b = bytes[i];
            sb.Append(b is 0x1B or 0x0D or 0x0A or 0x09 or 0x08 or 0x00 ? (char)b : Cp437[b]);
        }
        return sb.ToString();
    }

    Cell[] Row(int row)
    {
        while (_rows.Count <= row)
            _rows.Add(Array.Empty<Cell>());
        return _rows[row];
    }

    void Put(int row, int col, string text, Style style)
    {
        var cells = Row(row);
        if (cells.Length <= col)
        {
            Array.Resize(ref cells, Math.Max(col + 1, Math.Min(cells.Length * 2, col + 64)));
            _rows[row] = cells;
        }
        cells[col] = new Cell { Text = text, Style = style };
    }

    void Interpret(string text, int wrapAt)
    {
        int row = 0, col = 0, savedRow = 0, savedCol = 0;
        var style = Style.Default;
        int lastRow = -1, lastCol = -1;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\r':
                    col = 0;
                    continue;
                case '\n':
                    row++;
                    col = 0;
                    continue;
                case '\t':
                    col = Math.Min((col / 8 + 1) * 8, wrapAt == int.MaxValue ? int.MaxValue : wrapAt - 1);
                    continue;
                case '\b':
                    col = Math.Max(0, col - 1);
                    continue;
                case '\0':
                    continue;
                case '\x1b':
                    i = Escape(text, i, ref row, ref col, ref savedRow, ref savedCol, ref style, wrapAt);
                    continue;
            }

            string glyph;
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                glyph = text.Substring(i, 2);
                i++;
            }
            else
            {
                glyph = c.ToString();
            }

            // A combining mark belongs to the cell before it.
            var category = CharUnicodeInfo.GetUnicodeCategory(glyph, 0);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
                && lastRow >= 0)
            {
                ref var previous = ref _rows[lastRow][lastCol];
                previous.Text += glyph;
                continue;
            }

            if (char.IsControl(glyph[0]))
                continue;

            if (col >= wrapAt)
            {
                row++;
                col = 0;
            }

            Put(row, col, glyph, style);
            lastRow = row;
            lastCol = col;
            col++;
        }
    }

    /// <summary>Applies the escape sequence starting at <paramref name="start"/>; returns the index of its last character.</summary>
    int Escape(string text, int start, ref int row, ref int col, ref int savedRow, ref int savedCol, ref Style style, int wrapAt)
    {
        int i = start + 1;
        if (i >= text.Length)
            return start;

        if (text[i] == ']')
        {
            // OSC: up to BEL or ST, and nothing to draw.
            for (i++; i < text.Length; i++)
            {
                if (text[i] == '\a')
                    return i;
                if (text[i] == '\x1b' && i + 1 < text.Length && text[i + 1] == '\\')
                    return i + 1;
            }
            return text.Length - 1;
        }

        if (text[i] != '[')
            return i; // a two-character escape; none of them draws

        int paramStart = ++i;
        while (i < text.Length && text[i] is >= '0' and <= '?' or ' ')
            i++;
        if (i >= text.Length)
            return text.Length - 1;

        char final = text[i];
        string raw = text[paramStart..i];
        bool isPrivate = raw.Length > 0 && raw[0] is '?' or '<' or '=' or '>';
        if (isPrivate)
            return i;

        int[] p = raw.Split(';').Select(s => int.TryParse(s, out var v) ? v : -1).ToArray();
        int Arg(int n, int fallback) => n < p.Length && p[n] > 0 ? p[n] : fallback;
        int maxCol = wrapAt == int.MaxValue ? int.MaxValue : wrapAt - 1;

        switch (final)
        {
            case 'm':
                style = Sgr(p, style);
                break;
            case 'A':
                row = Math.Max(0, row - Arg(0, 1));
                break;
            case 'B':
                row += Arg(0, 1);
                break;
            case 'C':
                col = (int)Math.Min((long)col + Arg(0, 1), maxCol);
                break;
            case 'D':
                col = Math.Max(0, Math.Min(col, maxCol) - Arg(0, 1));
                break;
            case 'E':
                row += Arg(0, 1);
                col = 0;
                break;
            case 'F':
                row = Math.Max(0, row - Arg(0, 1));
                col = 0;
                break;
            case 'G':
                col = Math.Min(Arg(0, 1) - 1, maxCol);
                break;
            case 'd':
                row = Arg(0, 1) - 1;
                break;
            case 'H':
            case 'f':
                row = Arg(0, 1) - 1;
                col = Math.Min(Arg(1, 1) - 1, maxCol);
                break;
            case 'J':
                if (Arg(0, 0) == 2)
                {
                    _rows.Clear();
                    row = col = 0;
                }
                break;
            case 'K':
                {
                    var cells = Row(row);
                    int mode = Arg(0, 0);
                    int from = mode == 0 ? col : 0;
                    int to = mode == 1 ? Math.Min(col + 1, cells.Length) : cells.Length;
                    for (int c = from; c < to; c++)
                        cells[c] = default;
                }
                break;
            case 's':
                savedRow = row;
                savedCol = col;
                break;
            case 'u':
                row = savedRow;
                col = savedCol;
                break;
            case 't':
                // PabloDraw's 24-bit colour: ESC[0;r;g;bt for the background, ESC[1;r;g;bt for the foreground.
                if (p.Length == 4 && p[0] is 0 or 1)
                {
                    int rgb = RgbFlag | Math.Clamp(p[1], 0, 255) << 16 | Math.Clamp(p[2], 0, 255) << 8 | Math.Clamp(p[3], 0, 255);
                    style = p[0] == 1 ? style with { Fg = rgb } : style with { Bg = rgb };
                }
                break;
        }

        return i;
    }

    static Style Sgr(int[] p, Style style)
    {
        if (p.Length == 0)
            return Style.Default;

        for (int k = 0; k < p.Length; k++)
        {
            int code = Math.Max(0, p[k]);
            switch (code)
            {
                case 0: style = Style.Default; break;
                case 1: style = style with { Attrs = style.Attrs | Attr.Bold }; break;
                case 2: style = style with { Attrs = style.Attrs | Attr.Faint }; break;
                case 3: style = style with { Attrs = style.Attrs | Attr.Italic }; break;
                case 4: style = style with { Attrs = style.Attrs | Attr.Underline }; break;
                case 5 or 6: style = style with { Attrs = style.Attrs | Attr.Blink }; break;
                case 7: style = style with { Attrs = style.Attrs | Attr.Reverse }; break;
                case 22: style = style with { Attrs = style.Attrs & ~(Attr.Bold | Attr.Faint) }; break;
                case 23: style = style with { Attrs = style.Attrs & ~Attr.Italic }; break;
                case 24: style = style with { Attrs = style.Attrs & ~Attr.Underline }; break;
                case 25: style = style with { Attrs = style.Attrs & ~Attr.Blink }; break;
                case 27: style = style with { Attrs = style.Attrs & ~Attr.Reverse }; break;
                case >= 30 and <= 37: style = style with { Fg = code - 30 }; break;
                case 39: style = style with { Fg = DefaultColor }; break;
                case >= 40 and <= 47: style = style with { Bg = code - 40 }; break;
                case 49: style = style with { Bg = DefaultColor }; break;
                case >= 90 and <= 97: style = style with { Fg = code - 90 + 8 }; break;
                case >= 100 and <= 107: style = style with { Bg = code - 100 + 8 }; break;
                case 38 or 48:
                    {
                        int? color = null;
                        if (k + 2 < p.Length && p[k + 1] == 5)
                        {
                            color = Math.Clamp(p[k + 2], 0, 255);
                            k += 2;
                        }
                        else if (k + 4 < p.Length && p[k + 1] == 2)
                        {
                            color = RgbFlag | Math.Clamp(p[k + 2], 0, 255) << 16 | Math.Clamp(p[k + 3], 0, 255) << 8 | Math.Clamp(p[k + 4], 0, 255);
                            k += 4;
                        }
                        if (color is { } c)
                            style = code == 38 ? style with { Fg = c } : style with { Bg = c };
                    }
                    break;
            }
        }

        return style;
    }

    /// <summary>
    /// The escape sequences that draw rows <paramref name="top"/> onwards into the window area at
    /// <paramref name="screenRow"/>, <paramref name="screenCol"/> (1-based), clipped to
    /// <paramref name="cols"/> by <paramref name="rows"/>.
    /// </summary>
    public string Render(int top, int screenRow, int screenCol, int cols, int rows)
    {
        var sb = new StringBuilder();
        int width = Math.Min(Width, cols);

        // Off while drawing: a cell written in the last column must not wrap, and one in the bottom
        // right corner must not scroll the screen.
        sb.Append("\x1b[?7l");

        for (int r = 0; r < rows && top + r < Height; r++)
        {
            var cells = _rows[top + r];
            sb.Append("\x1b[").Append(screenRow + r).Append(';').Append(screenCol).Append('H');
            Style? current = null;
            for (int c = 0; c < width; c++)
            {
                var cell = c < cells.Length ? cells[c] : default;
                var style = cell.Text == null ? Style.Default : cell.Style;
                if (style != current)
                {
                    AppendSgr(sb, style);
                    current = style;
                }
                sb.Append(cell.Text ?? " ");
            }
            sb.Append("\x1b[0m");
        }

        sb.Append("\x1b[?7h");
        return sb.ToString();
    }

    void AppendSgr(StringBuilder sb, Style style)
    {
        int fg = style.Fg, bg = style.Bg;
        var attrs = style.Attrs;

        if (IsDos)
        {
            // The screen the art was drawn on: light grey on black, bold as a bright foreground and,
            // with iCE colours, blink as a bright background.
            if (fg == DefaultColor) fg = 7;
            if (bg == DefaultColor) bg = 0;
            if (attrs.HasFlag(Attr.Bold) && fg is >= 0 and < 8)
            {
                fg += 8;
                attrs &= ~Attr.Bold;
            }
            if (IceColors && attrs.HasFlag(Attr.Blink) && bg is >= 0 and < 8)
            {
                bg += 8;
                attrs &= ~Attr.Blink;
            }
        }

        sb.Append("\x1b[0");
        if (attrs.HasFlag(Attr.Bold)) sb.Append(";1");
        if (attrs.HasFlag(Attr.Faint)) sb.Append(";2");
        if (attrs.HasFlag(Attr.Italic)) sb.Append(";3");
        if (attrs.HasFlag(Attr.Underline)) sb.Append(";4");
        if (attrs.HasFlag(Attr.Blink)) sb.Append(";5");
        if (attrs.HasFlag(Attr.Reverse)) sb.Append(";7");
        AppendColor(sb, fg, foreground: true);
        AppendColor(sb, bg, foreground: false);
        sb.Append('m');
    }

    static void AppendColor(StringBuilder sb, int color, bool foreground)
    {
        if (color == DefaultColor)
            return;
        if ((color & RgbFlag) != 0)
            sb.Append(foreground ? ";38;2;" : ";48;2;")
                .Append(color >> 16 & 0xFF).Append(';').Append(color >> 8 & 0xFF).Append(';').Append(color & 0xFF);
        else if (color < 8)
            sb.Append(';').Append((foreground ? 30 : 40) + color);
        else if (color < 16)
            sb.Append(';').Append((foreground ? 90 : 100) + color - 8);
        else
            sb.Append(foreground ? ";38;5;" : ";48;5;").Append(color);
    }

    static readonly string Cp437 =
        "\u0000☺☻♥♦♣♠•◘○◙♂♀♪♫☼►◄↕‼¶§▬↨↑↓→←∟↔▲▼" +
        " !\"#$%&'()*+,-./0123456789:;<=>?" +
        "@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_" +
        "`abcdefghijklmnopqrstuvwxyz{|}~⌂" +
        "ÇüéâäàåçêëèïîìÄÅÉæÆôöòûùÿÖÜ¢£¥₧ƒ" +
        "áíóúñÑªº¿⌐¬½¼¡«»░▒▓│┤╡╢╖╕╣║╗╝╜╛┐" +
        "└┴┬├─┼╞╟╚╔╩╦╠═╬╧╨╤╥╙╘╒╓╫╪┘┌█▄▌▐▀" +
        "αßΓπΣσµτΦΘΩδ∞φε∩≡±≥≤⌠⌡÷≈°∙·√ⁿ²■ ";
}
