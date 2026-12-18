using WinUtil.Models;

namespace WinUtil.Services;

internal static class SpotlightActionCatalog
{
    internal static IReadOnlyList<SpotlightAction> All => Create(() => WidgetSettings.Default);

    internal static IReadOnlyList<SpotlightAction> Create(Func<WidgetSettings> settingsProvider) =>
    [
        SpotlightAction.CreateGenerator(
            SpotlightActionIds.Uuid,
            SpotlightActionCategories.Generators,
            "Generate UUID",
            "Create a new globally unique identifier.",
            ["uuid", "guid", "identifier", "generate uuid"],
            () => GenerateUuid(settingsProvider().UuidVersion)),
        SpotlightAction.CreateGenerator(
            SpotlightActionIds.Password,
            SpotlightActionCategories.Generators,
            "Generate password",
            "Create a secure password using your saved settings.",
            ["password", "secure", "generate password"],
            () => PasswordGenerator.Generate(settingsProvider())),
        SpotlightAction.CreateGenerator(
            SpotlightActionIds.JwtSecret,
            SpotlightActionCategories.Generators,
            "Generate JWT secret",
            "Create a Base64URL secret for JWT signing.",
            ["jwt", "jwt secret", "token", "hmac", "secret"],
            () => JwtSecretGenerator.Generate(settingsProvider())),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.FormatJson,
            SpotlightActionCategories.Json,
            "Format JSON",
            "Pretty-print your selected JSON and replace it in place.",
            ["json", "format json", "prettify json", "beautify json"],
            JsonTextFormatter.Format),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.MinifyJson,
            SpotlightActionCategories.Json,
            "Minify JSON",
            "Remove whitespace from selected JSON.",
            ["json", "minify json", "compact json"],
            JsonTextFormatter.Minify),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.Base64Encode,
            SpotlightActionCategories.Encoding,
            "Base64 encode",
            "Encode the selected text as Base64.",
            ["base64", "encode", "base64 encode"],
            TextTransformations.Base64Encode),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.Base64Decode,
            SpotlightActionCategories.Encoding,
            "Base64 decode",
            "Decode selected Base64 as UTF-8 text.",
            ["base64", "decode", "base64 decode"],
            TextTransformations.Base64Decode),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.UrlEncode,
            SpotlightActionCategories.Encoding,
            "URL encode",
            "Percent-encode the selected text.",
            ["url", "encode", "url encode", "percent encode"],
            TextTransformations.UrlEncode),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.UrlDecode,
            SpotlightActionCategories.Encoding,
            "URL decode",
            "Decode percent-encoded selected text.",
            ["url", "decode", "url decode", "percent decode"],
            TextTransformations.UrlDecode),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.Uppercase,
            SpotlightActionCategories.Case,
            "Convert to uppercase",
            "Replace selected text with uppercase characters.",
            ["uppercase", "upper", "case", "convert uppercase"],
            TextTransformations.ToUpperInvariant),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.Lowercase,
            SpotlightActionCategories.Case,
            "Convert to lowercase",
            "Replace selected text with lowercase characters.",
            ["lowercase", "lower", "case", "convert lowercase"],
            TextTransformations.ToLowerInvariant),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.SentenceCase,
            SpotlightActionCategories.Case,
            "Convert to sentence case",
            "Capitalize each sentence and lowercase the remaining letters, preserving spacing.",
            ["sentence case", "sentence", "case"],
            TextTransformations.ToSentenceCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.TitleCase,
            SpotlightActionCategories.Case,
            "Convert to title case",
            "Capitalize each word in the selected text.",
            ["title case", "title", "capitalize", "case"],
            TextTransformations.ToTitleCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.CamelCase,
            SpotlightActionCategories.Case,
            "Convert to camelCase",
            "Join words with a lowercase first word and capitalized following words: helloWorld.",
            ["camel case", "camelcase", "camel", "case"],
            TextTransformations.ToCamelCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.PascalCase,
            SpotlightActionCategories.Case,
            "Convert to PascalCase",
            "Join words with an uppercase first letter for each word: HelloWorld.",
            ["pascal case", "pascalcase", "pascal", "case"],
            TextTransformations.ToPascalCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.SnakeCase,
            SpotlightActionCategories.Case,
            "Convert to snake_case",
            "Join lowercase words with underscores: hello_world.",
            ["snake case", "snake_case", "snake", "case"],
            TextTransformations.ToSnakeCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.KebabCase,
            SpotlightActionCategories.Case,
            "Convert to kebab-case",
            "Join lowercase words with hyphens: hello-world.",
            ["kebab case", "kebab-case", "kebab", "hyphen", "case"],
            TextTransformations.ToKebabCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.ConstantCase,
            SpotlightActionCategories.Case,
            "Convert to CONSTANT_CASE",
            "Join uppercase words with underscores: HELLO_WORLD.",
            ["constant case", "constant_case", "constant", "screaming snake", "case"],
            TextTransformations.ToConstantCase),
        SpotlightAction.CreateSelectedTextTransformer(
            SpotlightActionIds.ToggleCase,
            SpotlightActionCategories.Case,
            "Convert to toggle case",
            "Swap uppercase and lowercase letters in the selected text.",
            ["toggle case", "toggle", "swap case", "invert case", "case"],
            TextTransformations.ToToggleCase)
    ];

    internal static IReadOnlyList<SpotlightAction> Filter(string query) => Filter(All, query);

    internal static IReadOnlyList<SpotlightAction> Filter(IReadOnlyList<SpotlightAction> actions, string query)
        => SpotlightSearch.Rank(actions, query);

    private static string GenerateUuid(UuidVersion uuidVersion) => uuidVersion switch
    {
        UuidVersion.Version4 => Guid.NewGuid().ToString(),
        UuidVersion.Version7 => Guid.CreateVersion7().ToString(),
        _ => throw new ArgumentOutOfRangeException(nameof(uuidVersion), uuidVersion, "Unsupported UUID version.")
    };
}
