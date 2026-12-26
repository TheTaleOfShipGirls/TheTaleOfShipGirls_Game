using System.Buffers;
using System.Text;

namespace Maritime;

public static class PlainText
{
    /// <summary>
    /// Whether text can stand as a name or an identifier: on one line, not blank or padded, and without characters that
    /// break a line or cannot be seen. Two of those do not count as control characters in Unicode.
    /// </summary>
    public static bool IsName(string? text) => !string.IsNullOrWhiteSpace(text) && text == text.Trim() && CanBeSaved(text)
        && !text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029');

    /// <summary>
    /// Whether text survives being saved. Half of a character pair would silently become another
    /// character, so two different names could turn into one.
    /// </summary>
    public static bool CanBeSaved(string? text)
    {
        if (text is null) return false;
        for (var rest = text.AsSpan(); !rest.IsEmpty;)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out var used) != OperationStatus.Done) return false;
            rest = rest[used..];
        }
        return true;
    }
}
