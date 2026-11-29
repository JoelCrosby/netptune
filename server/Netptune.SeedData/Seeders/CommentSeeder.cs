using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class CommentSeeder : ISeeder
{
    private const int CommentedTaskPercent = 31;
    private const string RelatedTaskToken = "{relatedTask}";

    private static readonly string[] Bodies =
    [
        """
        Picked this up and did a first pass. Notes so far:

        - The current behaviour is covered by exactly one test, and it asserts the bug
        - Most of the change is in the handler; the repository query only needs a new filter
        - I'd like to split the migration into its own PR so it can go out first

        I'll open a draft PR tomorrow. If anyone has strong opinions on the naming, now is a good time.
        """,
        """
        Root cause found. We build the cache key from `workspaceId` only, so two projects in the same
        workspace share an entry and whichever loads first wins.

        Fix is to include the project id in the key. I checked the other callers of `CacheKeys.For` and this is
        the only one missing it.
        """,
        """
        Reviewed the PR. Overall it's in good shape, a few things before it merges:

        1. The retry loop has no upper bound when the server returns `503` with no `Retry-After`
        2. `ParseResponse` swallows the exception and returns `null`, which hides the real error in the logs
        3. Can we add a test for the empty-list case? That's what broke last time

        None of these are big. Happy to pair on (1) if it helps.
        """,
        """
        Status update for standup:

        - Backend part is merged and deployed to staging
        - UI is about 70% done, the empty state and error state are left
        - Blocked on copy for the confirmation dialog, asked in the design channel

        Should still land this sprint.
        """,
        """
        I measured this on the staging dataset before and after:

        | | before | after |
        |---|---|---|
        | p50 | 410 ms | 95 ms |
        | p99 | 2.3 s | 310 ms |

        The p99 improvement is mostly from removing the second round trip. Good enough to ship; we can look at
        the serialisation cost separately.
        """,
        """
        This overlaps with {relatedTask}. If we do that one first, most of the work here goes away, because
        the shared code path gets rewritten anyway.

        Suggest we move this to the next sprint and revisit once the other one is merged.
        """,
        """
        Testing notes from QA:

        - [x] Happy path on Chrome, Firefox and Safari
        - [x] Keyboard only
        - [ ] Screen reader (VoiceOver) — the announcement fires twice
        - [ ] Slow 3G profile — spinner never clears if the request times out

        Sending back for the last two.
        """,
        """
        Quick summary of the discussion in the planning call so it doesn't get lost:

        - We agreed not to support the legacy format; nobody has used it in 18 months
        - The flag stays on for one release, then gets removed
        - Docs need a migration note, I'll write it

        Updated the acceptance criteria to match.
        """,
        """
        Reproduced it. Steps:

        1. Create a task with a due date on the last day of the month
        2. Change the workspace timezone to anything west of UTC
        3. Reload the board

        The card shows the previous day. The API returns the right date, so this is purely the client
        converting it to a `Date` at midnight UTC.
        """,
        """
        I'm not convinced we should add another config option here. Every option we add is one more thing to
        test and document, and the default is right for almost everyone.

        Could we ship with the default only, and add the option if someone actually asks for it?
        """,
        """
        Deployed to production at 14:20. Watching the dashboards for the next hour.

        Error rate is flat, latency is slightly down. I'll close this once the overnight batch job has run
        cleanly against the new code.
        """,
        """
        Heads up: this touches the same files as {relatedTask}. Let's agree on who merges first so we don't
        spend an afternoon on conflicts. I'm fine going second.
        """,
        """
        Wrote up the options:

        - **Option A:** fix it in the client. Small, but every other client still has the bug.
        - **Option B:** fix it in the API and version the response. Correct, but needs a deprecation period.
        - **Option C:** both, with the client fix as a stopgap.

        I lean towards C. Thoughts?
        """,
        """
        The flaky test turned out to be real. It fails when the two requests land in the same millisecond,
        because we order by `created_at` only. Added `id` as a tie-breaker and the test has passed 500 runs in a
        row locally.
        """,
        "This will cause an N+1 on the list endpoint. Should we `.Include()` the related rows here?",
        "Looks good overall. Let's add a test for the 401 case before merging.",
        "Confirmed fixed on staging. Closing this out.",
        "Do we need to handle the case where the token has already been revoked? Feels like an edge case we'll hit in production.",
        "The error message here is a bit cryptic for end users. Maybe \"Session expired, please sign in again\"?",
        "I left some inline comments. Main concern is the lack of retry logic on the third-party call.",
        "We should gate this behind a feature flag until QA signs off.",
        "Reproduced locally. The issue is the background fetch interval resetting on foreground transition.",
        "Nice implementation. One suggestion: move the validation into its own class so we can unit test it on its own.",
        "This is a breaking change for anyone using the v1 API. Should we version the endpoint?",
        "Performance looks good in the profiler. The p99 latency on that query dropped from 340ms to 42ms.",
        "Blocked on design approval for the new modal layout. Following up with the design team.",
        "Added the migration. Will hold off applying it to production until the next maintenance window.",
        "The end-to-end test is flaky in CI: it times out waiting for the WebSocket connection. Will investigate.",
        "Done. Deployed to staging as part of the v1.4.2 release.",
        "Is there a reason we're not using the existing `RateLimitMiddleware` here? It already handles backoff.",
        "The logic looks correct but the variable names make it hard to follow. Left suggestions on the PR.",
        "I can reproduce this with a fresh database but not in the shared dev environment. Possibly a migration ordering issue.",
        "The acceptance criteria are a bit vague. Can we get product to clarify before we start?",
        "Approved. Ship it.",
        "+1, this has bitten me twice this month.",
        "Moving this back to To Do, the approach in the PR won't work with multiple regions.",
        "Can we split this? The second half is a separate change and would be easier to review on its own.",
        "Thanks for the quick turnaround on this.",
        "Related: {relatedTask}",
        "Checked with support, three customers have reported this since Monday.",
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var random = new Random(42);
        var latest = context.Now.AddMinutes(-10);

        foreach (var task in context.Tasks)
        {
            var isCommented = random.Next(100) < CommentedTaskPercent;

            if (!isCommented)
            {
                continue;
            }

            var count = CommentCount(random);
            var contributors = context.ContributorsFor(task.Workspace!);
            var commentedAt = task.CreatedAt;

            for (var index = 0; index < count; index++)
            {
                commentedAt = commentedAt.AddHours(4 + random.Next(44)).AddMinutes(random.Next(60));

                var body = ResolveBody(context, task, Bodies[random.Next(Bodies.Length)]);
                var author = contributors[random.Next(contributors.Count)];
                var createdAt = commentedAt > latest ? latest.AddSeconds(index) : commentedAt;

                context.Comments.Add(new Comment
                {
                    Body = body,
                    EntityId = task.Id,
                    EntityType = EntityType.Task,
                    Owner = author,
                    CreatedByUserId = author.Id,
                    WorkspaceId = task.WorkspaceId,
                    CreatedAt = createdAt,
                });
            }
        }

        await dbContext.Comments.AddRangeAsync(context.Comments, ct);
    }

    private static int CommentCount(Random random)
    {
        var roll = random.Next(100);

        return roll switch
        {
            < 75 => 1,
            < 90 => 2,
            < 96 => 3,
            _ => 4,
        };
    }

    private static string ResolveBody(SeedContext context, ProjectTask task, string body)
    {
        var hasRelatedTask = body.Contains(RelatedTaskToken);

        if (!hasRelatedTask)
        {
            return body;
        }

        var projectTasks = context.Tasks.Where(item => item.Project == task.Project).ToList();
        var taskIndex = projectTasks.IndexOf(task);
        var related = projectTasks[(taskIndex + 7) % projectTasks.Count];
        var reference = $"[[task:{task.Project!.Key}-{related.ProjectScopeId}|{related.Name}]]";

        return body.Replace(RelatedTaskToken, reference);
    }
}
