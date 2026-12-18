using System.Globalization;
using System.Text;

namespace WinUtil.Services;

internal static class TextTransformations
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static string Base64Decode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        try
        {
            return Utf8.GetString(Convert.FromBase64String(text));
        }
        catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
        {
            throw new TextTransformationException("The selected text is not valid Base64.");
        }
    }

    internal static string Base64Encode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Convert.ToBase64String(Utf8.GetBytes(text));
    }

    internal static string ToLowerInvariant(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.ToLowerInvariant();
    }

    internal static string ToUpperInvariant(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.ToUpperInvariant();
    }

    internal static string ToSentenceCase(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var runes = text.EnumerateRunes().ToArray();
        var result = new StringBuilder(text.Length);
        var capitalizeNext = true;

        for (var index = 0; index < runes.Length; index++)
        {
            var rune = runes[index];
            result.Append((capitalizeNext ? Rune.ToUpperInvariant(rune) : Rune.ToLowerInvariant(rune)).ToString());

            if (Rune.IsLetter(rune))
            {
                capitalizeNext = false;
            }
            else if (rune.Value is '\r' or '\n' or '\u2028' or '\u2029' or '!' or '?' or '。' or '！' or '？' or '…'
                || (rune.Value == '.' && !(index > 0 && index + 1 < runes.Length
                    && Rune.IsDigit(runes[index - 1]) && Rune.IsDigit(runes[index + 1]))))
            {
                capitalizeNext = true;
            }
        }

        return result.ToString();
    }

    internal static string ToTitleCase(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant());
    }

    internal static string ToCamelCase(string text) => string.Concat(SplitWords(text)
        .Select((word, index) => index == 0 ? word : CapitalizeWord(word)));

    internal static string ToPascalCase(string text) => string.Concat(SplitWords(text).Select(CapitalizeWord));

    internal static string ToSnakeCase(string text) => string.Join('_', SplitWords(text));

    internal static string ToKebabCase(string text) => string.Join('-', SplitWords(text));

    internal static string ToConstantCase(string text) => ToSnakeCase(text).ToUpperInvariant();

    internal static string ToToggleCase(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new StringBuilder(text.Length);

        foreach (var rune in text.EnumerateRunes())
        {
            result.Append((Rune.IsUpper(rune) ? Rune.ToLowerInvariant(rune) : Rune.ToUpperInvariant(rune)).ToString());
        }

        return result.ToString();
    }

    internal static string UrlDecode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Uri.UnescapeDataString(text);
    }

    internal static string UrlEncode(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Uri.EscapeDataString(text);
    }

    private static string CapitalizeWord(string word)
    {
        var first = Rune.GetRuneAt(word, 0);
        return Rune.ToUpperInvariant(first).ToString() + word[first.Utf16SequenceLength..];
    }

    private static IReadOnlyList<string> SplitWords(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var runes = text.EnumerateRunes().ToArray();
        var words = new List<string>();
        var word = new StringBuilder();
        var previous = default(Rune);

        for (var index = 0; index < runes.Length; index++)
        {
            var rune = runes[index];
            var isMark = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

            if (!Rune.IsLetterOrDigit(rune) && !isMark)
            {
                if (word.Length > 0)
                {
                    words.Add(word.ToString());
                    word.Clear();
                }

                continue;
            }

            var startsWord = word.Length > 0 && Rune.IsUpper(rune)
                && (Rune.IsLower(previous) || Rune.IsDigit(previous)
                    || (Rune.IsUpper(previous) && index + 1 < runes.Length && Rune.IsLower(runes[index + 1])));

            if (startsWord)
            {
                words.Add(word.ToString());
                word.Clear();
            }

            if (!isMark || word.Length > 0)
            {
                word.Append(Rune.ToLowerInvariant(rune).ToString());
            }

            if (!isMark)
            {
                previous = rune;
            }
        }

        if (word.Length > 0)
        {
            words.Add(word.ToString());
        }

        return words;
    }
}

internal sealed class TextTransformationException : Exception
{
    internal TextTransformationException(string message)
        : base(message)
    {
    }
}
