using System.Text.RegularExpressions;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.SeedData.Files;

namespace Netptune.SeedData.Pages;

public static partial class SeedPageText
{
    private const string SectionMarker = "## ";

    public static string ResolveEntityTokens(string body, Workspace workspace, SeedContext context)
    {
        var withImages = ResolveImageTokens(body, context);

        return PlaceholderPattern().Replace(withImages, match =>
        {
            var kind = match.Groups["kind"].Value;
            var key = match.Groups["key"].Value;

            return kind switch
            {
                "task" => TaskToken(context.TaskBySystemId(workspace, key)),
                "done" => Checkbox(context.TaskBySystemId(workspace, key)),
                "user" => UserToken(context.MemberByFirstname(workspace, key)),
                _ => match.Value,
            };
        });
    }

    // An image is only seeded when local object storage is configured. Without it the placeholder goes, along
    // with the blank line that set it apart as its own paragraph.
    private static string ResolveImageTokens(string body, SeedContext context)
    {
        return ImageTokenPattern().Replace(body, match =>
        {
            var key = match.Groups["key"].Value;
            var isSeeded = context.InlineImages.TryGetValue(key, out var file);

            if (!isSeeded)
            {
                return string.Empty;
            }

            var imageMarkdown = SeedFileKeys.InlineImageMarkdown(file!);

            return $"{match.Groups["lead"].Value}{imageMarkdown}";
        });
    }

    public static string ResolvePageTokens(string body, Func<string, Page> pageByKey)
    {
        return PageTokenPattern().Replace(body, match =>
        {
            var page = pageByKey(match.Groups["key"].Value);

            return $"[[page:{page.Id}|{Label(page.Title)}]]";
        });
    }

    public static string WithoutPageTokens(string body, Func<string, string> titleByKey)
    {
        return PageTokenPattern().Replace(body, match => titleByKey(match.Groups["key"].Value));
    }

    public static bool HasPageTokens(string? body)
    {
        return body is not null && PageTokenPattern().IsMatch(body);
    }

    public static List<string> Sections(string body)
    {
        var sections = new List<List<string>> { new() };
        var insideFence = false;

        foreach (var line in body.Split('\n'))
        {
            var isFence = line.TrimStart().StartsWith("```", StringComparison.Ordinal);
            var startsSection = !insideFence && line.StartsWith(SectionMarker, StringComparison.Ordinal);

            if (isFence)
            {
                insideFence = !insideFence;
            }

            if (startsSection)
            {
                sections.Add([]);
            }

            sections[^1].Add(line);
        }

        return sections
            .Select(lines => string.Join('\n', lines).Trim())
            .Where(section => section.Length > 0)
            .ToList();
    }

    public static string FirstSections(string body, int count)
    {
        var kept = Sections(body).Take(count);

        return string.Join("\n\n", kept);
    }

    // Same characters the client's page reference syntax drops from a label.
    public static string Label(string text)
    {
        var withoutSyntax = LabelSyntaxPattern().Replace(text, " ").Replace("://", " ", StringComparison.Ordinal);

        return WhitespacePattern().Replace(withoutSyntax, " ").Trim();
    }


    private static string TaskToken(ProjectTask task)
    {
        return $"[[task:{SystemId(task)}|{Label(task.Name)}]]";
    }

    private static string Checkbox(ProjectTask task)
    {
        var isDone = task.Status!.Category == StatusCategory.Done;

        return isDone ? "[x]" : "[ ]";
    }

    private static string UserToken(AppUser user) => $"[[user:{user.Id}|{Label(user.DisplayName)}]]";

    private static string SystemId(ProjectTask task) => $"{task.Project!.Key}-{task.ProjectScopeId}";

    [GeneratedRegex(@"\{\{(?<kind>task|done|user|page):(?<key>[^}\s]+)\}\}")]
    private static partial Regex PlaceholderPattern();

    [GeneratedRegex(@"(?<lead>\n\n)?\{\{image:(?<key>[^}\s]+)\}\}")]
    private static partial Regex ImageTokenPattern();

    [GeneratedRegex(@"\{\{page:(?<key>[^}\s]+)\}\}")]
    private static partial Regex PageTokenPattern();

    [GeneratedRegex(@"[\[\]|\n`*_~<>\\]")]
    private static partial Regex LabelSyntaxPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
