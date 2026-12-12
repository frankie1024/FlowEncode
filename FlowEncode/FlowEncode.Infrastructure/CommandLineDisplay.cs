namespace FlowEncode.Infrastructure;

internal static partial class CommandLineDisplay
{
    private static readonly char[] QuotedArgumentCharacters =
    [
        ' ',
        '\t',
        '"',
        '\'',
        ';',
        '|',
        '&',
        '<',
        '>',
        '(',
        ')'
    ];

    public static string JoinArguments(IEnumerable<string> arguments)
    {
        return string.Join(' ', arguments.Select(FormatArgument));
    }

    public static string FormatArgument(string value)
    {
        return ShouldQuote(value)
            ? Quote(value)
            : value;
    }

    private static bool ShouldQuote(string value)
    {
        return value.Length == 0
            || value.IndexOfAny(QuotedArgumentCharacters) >= 0
            || Path.IsPathFullyQualified(value);
    }
}
