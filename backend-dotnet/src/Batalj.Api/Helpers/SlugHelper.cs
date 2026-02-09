using System.Text.RegularExpressions;

namespace Batalj.Api.Helpers;

public static partial class SlugHelper
{
    public static string MakeSlug(string baseSlug)
    {
        var slug = baseSlug.ToLowerInvariant();
        slug = slug.Replace(' ', '-');
        slug = SwedishCharsRegex().Replace(slug, "a");
        slug = ORegex().Replace(slug, "o");
        slug = InvalidCharsRegex().Replace(slug, "");
        return slug;
    }

    [GeneratedRegex("[åä]")]
    private static partial Regex SwedishCharsRegex();

    [GeneratedRegex("ö")]
    private static partial Regex ORegex();

    [GeneratedRegex("[^a-z0-9-]")]
    private static partial Regex InvalidCharsRegex();
}
