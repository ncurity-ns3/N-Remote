using System.Text.RegularExpressions;

namespace Ncurity.Terminal;

public static class HighlightProfiles
{
    public const string UserProfileId = "user-custom";
    public const string UserProfileName = "사용자 지정";

    public static HighlightProfile Off() => new()
    {
        Id = "highlight-off",
        Name = "Highlight Off",
        Kind = HighlightProfileKind.Improved,
        SourceFileName = "",
        SourceSha256 = "",
        Version = "",
        Count = "0",
        Colors = "",
        Rules = []
    };

    public static HighlightProfile UserCustom(IReadOnlyList<HighlightRule>? rules = null)
    {
        var list = rules ?? [];
        return new HighlightProfile
        {
            Id = UserProfileId,
            Name = UserProfileName,
            Kind = HighlightProfileKind.Improved,
            SourceFileName = "",
            SourceSha256 = "",
            Version = "",
            Count = list.Count.ToString(),
            Colors = "",
            Rules = list
        };
    }

    public static bool IsProtected(string profileId) =>
        profileId is "ejes-original" or "sample-original" or "highlight-off" or UserProfileId;

    public static HighlightProfile CreateImproved(HighlightProfile original, string profileId, string profileName)
    {
        var rules = original.Rules.Select(rule =>
        {
            if (rule.UseRegex == "1" || string.IsNullOrEmpty(rule.Keyword))
                return rule;
            if (!rule.Keyword.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.'))
                return rule;
            return new HighlightRule
            {
                Number = rule.Number,
                Keyword = @"(?<![A-Za-z0-9_])" + Regex.Escape(rule.Keyword) + @"(?![A-Za-z0-9_])",
                Description = rule.Description,
                Enable = rule.Enable,
                UseRegex = "1",
                CaseSens = rule.CaseSens,
                TermBackColor = rule.TermBackColor,
                TextColorIndex = rule.TextColorIndex,
                BackColorIndex = rule.BackColorIndex,
                Bold = rule.Bold,
                Italic = rule.Italic,
                Underline = rule.Underline,
                Strikeout = rule.Strikeout
            };
        }).ToList();

        return new HighlightProfile
        {
            Id = profileId,
            Name = profileName,
            Kind = HighlightProfileKind.Improved,
            SourceFileName = original.SourceFileName,
            SourceSha256 = original.SourceSha256,
            Version = original.Version,
            Count = rules.Count.ToString(),
            Colors = original.Colors,
            Rules = rules
        };
    }
}
