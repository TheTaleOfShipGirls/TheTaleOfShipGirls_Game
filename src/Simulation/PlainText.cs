using System.Buffers;
using System.Text;

namespace Maritime.Simulation;

internal static class PlainText
{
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
