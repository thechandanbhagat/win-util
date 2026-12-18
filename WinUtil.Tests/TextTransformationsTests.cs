using System.Globalization;
using WinUtil.Services;
using WinUtil.ViewModels;

namespace WinUtil.Tests;

internal static class TextTransformationsTests
{
    private static readonly Func<string, string>[] CaseConverters =
    [
        TextTransformations.ToSentenceCase,
        TextTransformations.ToTitleCase,
        TextTransformations.ToCamelCase,
        TextTransformations.ToPascalCase,
        TextTransformations.ToSnakeCase,
        TextTransformations.ToKebabCase,
        TextTransformations.ToConstantCase,
        TextTransformations.ToToggleCase
    ];

    internal static void Base64EncodeAndDecodeRoundTripUtf8Text()
    {
        var encodedText = TextTransformations.Base64Encode("Grüße");
        var decodedText = TextTransformations.Base64Decode(encodedText);

        TestAssert.Equal("R3LDvMOfZQ==", encodedText);
        TestAssert.Equal("Grüße", decodedText);
    }

    internal static void Base64DecodeRejectsInvalidText()
    {
        try
        {
            TextTransformations.Base64Decode("not Base64");
        }
        catch (TextTransformationException exception)
        {
            TestAssert.Equal("The selected text is not valid Base64.", exception.Message);
            return;
        }

        throw new InvalidOperationException("Expected invalid Base64 to be rejected.");
    }

    internal static void UrlEncodeAndDecodeRoundTripText()
    {
        var encodedText = TextTransformations.UrlEncode("name=Ada Lovelace&role=admin");
        var decodedText = TextTransformations.UrlDecode(encodedText);

        TestAssert.Equal("name%3DAda%20Lovelace%26role%3Dadmin", encodedText);
        TestAssert.Equal("name=Ada Lovelace&role=admin", decodedText);
    }

    internal static void ChangeCaseUsesInvariantCasing()
    {
        TestAssert.Equal("HELLO WORLD", TextTransformations.ToUpperInvariant("Hello world"));
        TestAssert.Equal("hello world", TextTransformations.ToLowerInvariant("Hello WORLD"));
    }

    internal static void SentenceCaseRecognizesSentencesAndPreservesLayout()
    {
        var cases = new (string Input, string Expected)[]
        {
            ("hELLO WORLD. hOW ARE YOU? i AM FINE!", "Hello world. How are you? I am fine!"),
            ("  \"HELLO\"\tWORLD.\r\n\r\nNEXT LINE\nLAST LINE", "  \"Hello\"\tworld.\r\n\r\nNext line\nLast line"),
            ("THE VALUE IS 3.14 METRES. 123 NEXT SENTENCE.", "The value is 3.14 metres. 123 Next sentence."),
            ("ÉCOLE À PARIS！DÉJÀ VU？YES。NEXT…FINISH", "École à paris！Déjà vu？Yes。Next…Finish"),
            ("😀 \U00010400\U00010400. \U00010428", "😀 \U00010400\U00010428. \U00010400"),
            ("ONE\u2028TWO\u2029THREE", "One\u2028Two\u2029Three")
        };

        foreach (var (input, expected) in cases)
        {
            TestAssert.Equal(expected, TextTransformations.ToSentenceCase(input));
        }
    }

    internal static void TitleCaseCapitalizesWordsUsingInvariantCulture()
    {
        TestAssert.Equal("  Hello\tWorld\r\nÉcole À Paris", TextTransformations.ToTitleCase("  hELLO\tWORLD\r\nÉCOLE À PARIS"));
        TestAssert.Equal("Don't Stop", TextTransformations.ToTitleCase("DON'T STOP"));

        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            TestAssert.Equal("Istanbul Is Interesting", TextTransformations.ToTitleCase("ISTANBUL IS INTERESTING"));
            TestAssert.Equal("Istanbul is interesting", TextTransformations.ToSentenceCase("ISTANBUL IS INTERESTING"));
            TestAssert.Equal("istanbulId", TextTransformations.ToCamelCase("ISTANBUL ID"));
            TestAssert.Equal("IstanbulId", TextTransformations.ToPascalCase("ISTANBUL ID"));
            TestAssert.Equal("istanbul_id", TextTransformations.ToSnakeCase("ISTANBUL ID"));
            TestAssert.Equal("istanbul-id", TextTransformations.ToKebabCase("ISTANBUL ID"));
            TestAssert.Equal("ISTANBUL_ID", TextTransformations.ToConstantCase("istanbul id"));
            TestAssert.Equal("iI", TextTransformations.ToToggleCase("Ii"));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    internal static void IdentifierCasesSplitAcronymsAndExistingSeparators()
    {
        var cases = new (string Input, string Camel, string Pascal, string Snake, string Kebab, string Constant)[]
        {
            ("  hello\tWORLD\r\nagain  ", "helloWorldAgain", "HelloWorldAgain", "hello_world_again", "hello-world-again", "HELLO_WORLD_AGAIN"),
            ("XMLHttpRequest", "xmlHttpRequest", "XmlHttpRequest", "xml_http_request", "xml-http-request", "XML_HTTP_REQUEST"),
            ("helloWorld--foo_bar.baz", "helloWorldFooBarBaz", "HelloWorldFooBarBaz", "hello_world_foo_bar_baz", "hello-world-foo-bar-baz", "HELLO_WORLD_FOO_BAR_BAZ"),
            ("HTTP2Response", "http2Response", "Http2Response", "http2_response", "http2-response", "HTTP2_RESPONSE"),
            ("élève À PARIS", "élèveÀParis", "ÉlèveÀParis", "élève_à_paris", "élève-à-paris", "ÉLÈVE_À_PARIS"),
            ("cafe\u0301Value", "cafe\u0301Value", "Cafe\u0301Value", "cafe\u0301_value", "cafe\u0301-value", "CAFE\u0301_VALUE"),
            ("\U00010400\U00010428Value 😀 next", "\U00010428\U00010428ValueNext", "\U00010400\U00010428ValueNext", "\U00010428\U00010428_value_next", "\U00010428\U00010428-value-next", "\U00010400\U00010400_VALUE_NEXT"),
            ("123", "123", "123", "123", "123", "123"),
            (" --_😀 \u0301", "", "", "", "", "")
        };

        foreach (var (input, camel, pascal, snake, kebab, constant) in cases)
        {
            TestAssert.Equal(camel, TextTransformations.ToCamelCase(input));
            TestAssert.Equal(pascal, TextTransformations.ToPascalCase(input));
            TestAssert.Equal(snake, TextTransformations.ToSnakeCase(input));
            TestAssert.Equal(kebab, TextTransformations.ToKebabCase(input));
            TestAssert.Equal(constant, TextTransformations.ToConstantCase(input));
        }
    }

    internal static void ToggleCasePreservesSymbolsAndUnicode()
    {
        TestAssert.Equal("hELLO wORLD!\r\néCOLE 123 😀 \U00010428\U00010400", TextTransformations.ToToggleCase("Hello World!\r\nÉcole 123 😀 \U00010400\U00010428"));
    }

    internal static void CaseConversionsHandleNullEmptyAndMaximumInput()
    {
        var maximumInput = new string('a', SpotlightWorkspaceViewModel.MaximumInputLength);

        foreach (var convert in CaseConverters)
        {
            TestAssert.Equal(string.Empty, convert(string.Empty));
            TestAssert.Equal(maximumInput.Length, convert(maximumInput).Length);

            var rejectedNull = false;
            try
            {
                convert(null!);
            }
            catch (ArgumentNullException exception)
            {
                TestAssert.Equal("text", exception.ParamName);
                rejectedNull = true;
            }

            TestAssert.True(rejectedNull);
        }

        const string whitespace = " \t\r\n";
        TestAssert.Equal(whitespace, TextTransformations.ToSentenceCase(whitespace));
        TestAssert.Equal(whitespace, TextTransformations.ToTitleCase(whitespace));
        TestAssert.Equal(whitespace, TextTransformations.ToToggleCase(whitespace));
    }
}
