using System.Text.RegularExpressions;

namespace Netptune.SeedData.Seeders;

// Real descriptions are a mix of plain prose and Problem / Scope / Acceptance criteria documents, so a few
// tasks per project use the structured form. "{task:N}" becomes a [[task:KEY-N|name]] reference.
public static partial class StructuredTaskDescriptions
{
    private static readonly Dictionary<(string ProjectKey, int ScopeId), string> Descriptions = new()
    {
        [("PAT", 2)] = """
            ## Problem

            Mobile clients retry `POST /payments` when the connection drops after the request was sent. Each
            retry creates a new charge, and support refunded 14 duplicate payments last month.

            ## Scope

            - Accept an optional `Idempotency-Key` header on `POST /payments` and `POST /refunds`
            - Store the first response for each key for 24 hours, keyed by API key and request path
            - Return `409 Conflict` when the same key arrives with a different request body
            - The webhook side of this is tracked in {task:27}

            ## Acceptance criteria

            - [ ] A replayed request with the same key returns the stored status code and body
            - [ ] A key reused with a different body returns `409` with a `problem+json` body
            - [ ] Keys older than 24 hours are purged by the nightly cleanup job
            - [ ] The OpenAPI spec documents the header on both endpoints
            """,
        [("PAT", 9)] = """
            ## Problem

            A single integration partner sharing one API key across 40 workers can use the whole tenant's quota,
            and every other client on that workspace sees `429` responses.

            ## Scope

            - Sliding-window limit per API key, enforced in the gateway before the request reaches the API
            - Default of 600 requests per minute, overridable per key from the admin panel
            - Responses include `RateLimit-Limit`, `RateLimit-Remaining` and `RateLimit-Reset`
            - Requests short-circuited by {task:21} do not count against the caller's limit

            ## Acceptance criteria

            - [ ] Exceeding the limit returns `429` with a `Retry-After` header
            - [ ] Limits survive a gateway restart (counters live in Redis, not in memory)
            - [ ] Admins can see the current usage of each key on the key detail page
            - [ ] Load test shows less than 2 ms added latency at p99
            """,
        [("PAT", 27)] = """
            ## Problem

            Two API pods sometimes pick up the same webhook delivery during a rolling deploy, so the customer
            receives the event twice and our delivery log shows two successful attempts.

            ## Scope

            - Take a short-lived lock on `webhook_delivery:{id}` before sending
            - Release the lock on success, failure and timeout
            - Reuse the Redis connection from the cache layer rather than opening a new pool

            ## Acceptance criteria

            - [ ] A delivery is attempted at most once at a time across all pods
            - [ ] A pod that dies holding the lock does not block the delivery for more than 30 seconds
            - [ ] Integration test simulates two consumers racing for the same delivery
            - [ ] Payment retries from {task:2} are not affected
            """,
        [("MOB", 3)] = """
            ## Problem

            Field staff lose their changes when they edit tasks in areas with no signal. The app shows a spinner,
            then an error, and the edit is gone.

            ## Scope

            - Keep a local SQLite copy of the user's assigned tasks and the boards they opened in the last 7 days
            - Queue edits made offline and replay them in order when the connection returns
            - Show a small "Offline — changes will sync" banner instead of the error dialog
            - Conflict handling is covered separately in {task:25}

            ## Acceptance criteria

            - [ ] Tasks open and can be edited in flight mode after one online session
            - [ ] Queued edits sync within 10 seconds of reconnecting
            - [ ] The local database is cleared on sign-out
            - [ ] Cold start time does not regress by more than 100 ms on the reference Pixel 6
            """,
        [("MOB", 25)] = """
            ## Problem

            After an offline edit conflicts with a server change, the task list shows the task twice: once with
            the local version and once with the server version. Pull-to-refresh does not clear it.

            ## Scope

            - Merge on `taskId`, not on the local row id, when applying the sync response
            - Server wins for status and assignees; the newer edit wins for name and description
            - Log conflicts with the `sync.conflict` analytics event so we can see how often this happens

            ## Acceptance criteria

            - [ ] Reproduction steps from the bug report no longer produce a duplicate
            - [ ] Unit tests cover each field's conflict rule
            - [ ] Works with the offline queue from {task:3}
            """,
        [("MOB", 35)] = """
            ## Problem

            Tasks due on 30 March show as due on 29 March for users in Europe, because the app converts the
            due date to UTC midnight and back. It only happens on daylight saving changeover days.

            ## Scope

            - Treat due dates as calendar dates (`LocalDate` / `DateComponents`), never as instants
            - Fix the date picker, the task card and the "due soon" notification scheduler
            - Leave start and due times for meetings alone; they really are instants

            ## Acceptance criteria

            - [ ] A due date set on either changeover day shows the same date on iOS, Android and web
            - [ ] Snapshot tests cover `Europe/London`, `America/New_York` and `Australia/Sydney`
            - [ ] No change to how {task:18} handles locale formatting
            """,
        [("DSH", 5)] = """
            ## Problem

            The revenue overview runs four aggregation queries on every load. On large workspaces the panel
            takes 6–9 seconds and sometimes times out at the 10 second gateway limit.

            ## Scope

            - Cache each aggregation result for 5 minutes, keyed by workspace, date range and filters
            - Show "Updated 3 min ago" under the panel title so the delay is visible
            - Add a manual refresh button that bypasses the cache
            - Real-time updates ({task:3}) keep working for the live counters, which are not cached

            ## Acceptance criteria

            - [ ] Second load of the same view returns in under 300 ms
            - [ ] Changing any filter produces a fresh result, never another filter's cached one
            - [ ] Cache hit rate is exported as `dashboard_cache_hits_total`
            """,
        [("DSH", 35)] = """
            ## Problem

            Weekly totals near the start and end of a month are wrong. The query groups with
            `date_trunc('week', created_at)` in UTC, but the chart labels weeks in the workspace timezone, so
            some rows land in the neighbouring week.

            ## Scope

            - Group by week in the workspace timezone (`AT TIME ZONE workspace.tz`)
            - Use ISO weeks (Monday start) everywhere, matching the burn-down chart from {task:18}
            - Backfill is not needed; the reports are computed on read

            ## Acceptance criteria

            - [ ] Totals for the last week of a month match a manual count from the export
            - [ ] Regression test with a workspace in `Pacific/Auckland`
            - [ ] Week labels and grouping agree on every chart that shows weekly data
            """,
        [("MKT", 7)] = """
            ## Problem

            The site loads analytics and ad scripts before the visitor makes any choice. Legal flagged this as
            a GDPR risk, and California visitors need a "Do not sell or share" option.

            ## Scope

            - Consent banner with Accept all, Reject all and Customise, all equally prominent
            - Block `gtag`, LinkedIn and HubSpot scripts until the matching category is accepted
            - Store the choice in a first-party cookie for 12 months
            - Retargeting pixels from {task:31} must respect the same categories

            ## Acceptance criteria

            - [ ] No third-party requests before consent, checked in the network panel
            - [ ] Rejecting keeps the site fully usable
            - [ ] The banner passes keyboard and screen reader checks
            - [ ] Choice can be changed later from the footer link
            """,
        [("MKT", 26)] = """
            ## Problem

            The orange header CTA has a contrast ratio of 2.9:1 against white text. WCAG AA needs 4.5:1 for
            text of this size, and the audit tool marks every page as failing.

            ## Scope

            - Darken the brand orange for buttons only (`--cta-bg: #c2410c`), keeping the logo colour unchanged
            - Update hover and focus states to keep the same contrast
            - Check the pricing toggle ({task:19}) uses the same token

            ## Acceptance criteria

            - [ ] Contrast is at least 4.5:1 in default, hover and focus states
            - [ ] Lighthouse accessibility score is 100 on the home and pricing pages
            - [ ] Design has signed off the new shade
            """,
        [("CLI", 3)] = """
            ## Problem

            `workspace prune` and `sync --force` delete records with no preview. Two users have lost data by
            running them against the wrong profile.

            ## Scope

            - Add `--dry-run` to every command that deletes or overwrites remote data
            - In dry-run mode print what would change, grouped by type, and exit with code 0
            - Respect `--json` so the plan can be read by scripts ({task:9})

            ## Acceptance criteria

            - [ ] `netp workspace prune --dry-run` makes no write requests (checked against a mock server)
            - [ ] Output lists every record that would be removed
            - [ ] Help text for each destructive command mentions the flag
            """,
        [("CLI", 33)] = """
            ## Problem

            When `sync` fails for some projects but succeeds for others, the CLI prints the errors and exits with
            code 0. CI pipelines treat the run as green.

            ## Scope

            - Exit with `1` when any part of a command fails, and `2` for invalid usage
            - Print a one-line summary at the end: `3 synced, 1 failed`
            - Document the exit codes in the man page ({task:16})

            ## Acceptance criteria

            - [ ] Partial failure exits with `1` and still prints the successful results
            - [ ] Exit codes are covered by end-to-end tests
            - [ ] The changelog lists this as a behaviour change
            """,
        [("CMP", 2)] = """
            ## Problem

            Since 4.2.0, pressing Tab on the last focusable element in a `Modal` moves focus to the page behind it.
            The regression came from switching the trap to `inert` without a fallback for nested portals.

            ## Scope

            - Restore the sentinel-based trap for modals that render portals (menus, tooltips)
            - Keep `inert` on the background for browsers that support it
            - The `Drawer` has the same issue on close; tracked in {task:16}

            ## Acceptance criteria

            - [ ] Tab and Shift+Tab cycle inside the modal, including into an open dropdown
            - [ ] Escape closes the innermost layer only
            - [ ] Playwright test covers a modal containing a `Select`
            - [ ] No new axe violations in Storybook
            """,
        [("CMP", 28)] = """
            ## Problem

            A `Tooltip` inside a scrollable container stays at its original position when the container scrolls,
            so it floats over unrelated content.

            ## Scope

            - Listen to scroll events on every scrollable ancestor, not only `window`
            - Hide the tooltip when its trigger scrolls out of view
            - Share the positioning logic with the `Popover` so both behave the same ({task:7})

            ## Acceptance criteria

            - [ ] The tooltip follows its trigger inside `overflow: auto` containers
            - [ ] No measurable scroll jank with 200 tooltips on the page
            - [ ] Story added under `Tooltip / In scroll container`
            """,
        [("INF", 7)] = """
            ## Problem

            Eleven IAM users still have access keys older than 400 days, including the key used by the backup job.
            The security review requires rotation every 90 days.

            ## Scope

            - Move CI and the backup job to OIDC-federated roles so they need no static keys
            - Rotate the remaining human keys and set a 90-day expiry alert
            - Long term, keys should come from Vault ({task:34})

            ## Acceptance criteria

            - [ ] `aws iam list-access-keys` shows no key older than 90 days
            - [ ] Backup job runs successfully with the new role for three nights in a row
            - [ ] Alert fires in staging when a test key passes 80 days
            """,
        [("INF", 26)] = """
            ## Problem

            The primary PostgreSQL instance runs in one region. A regional outage would take the platform down
            until we restore from backup, which the last drill timed at 3 hours 40 minutes.

            ## Scope

            - Cross-region read replica in `eu-central-1`, promoted by a documented manual step
            - DNS failover for the connection endpoint with a 60 second TTL
            - Update the restore runbook from {task:11} with the promotion steps

            ## Acceptance criteria

            - [ ] Replica lag stays under 5 seconds during the busiest hour
            - [ ] A failover drill in staging completes in under 15 minutes
            - [ ] Applications reconnect without a redeploy
            - [ ] Cost estimate signed off before production rollout
            """,
        [("MON", 1)] = """
            ## Problem

            We alert on raw error rate, which pages for short spikes and misses slow, steady budget burn. Last
            month's incident consumed 60% of the API error budget before anyone noticed.

            ## Scope

            - Multi-window burn rate alerts for the API availability SLO (99.9% over 30 days)
            - Page at 14.4x over 1h and 5m; open a ticket at 1x over 3d and 6h
            - Link each alert to the runbook ({task:9})

            ## Acceptance criteria

            - [ ] Recording rules for `slo:api_errors:ratio_rate5m` and the longer windows exist
            - [ ] Replaying last month's incident data fires the page within 5 minutes
            - [ ] Old error-rate alert removed once the new one has run for two weeks
            """,
        [("MON", 10)] = """
            ## Problem

            Planned database maintenance pages the on-call engineer every time, even though the window is in the
            change calendar. People have started muting the whole service, which hides real alerts.

            ## Scope

            - Create Alertmanager silences automatically from approved change requests
            - Limit silences to the affected service and the maintenance window plus 15 minutes
            - Post the silence to `#ops-alerts` when it starts and ends

            ## Acceptance criteria

            - [ ] No pages during the next scheduled maintenance
            - [ ] Alerts for unrelated services still page during the window
            - [ ] Silences expire on their own; none are left open afterwards
            - [ ] Severity rules from {task:36} are unchanged
            """,
    };

    public static string? Find(string projectKey, int scopeId, IReadOnlyList<string> taskNames)
    {
        var hasDescription = Descriptions.TryGetValue((projectKey, scopeId), out var template);

        if (!hasDescription)
        {
            return null;
        }

        return TaskTokenPattern().Replace(template!, match =>
        {
            var referencedScopeId = int.Parse(match.Groups["scopeId"].Value);
            var referencedName = taskNames[referencedScopeId - 1];

            return $"[[task:{projectKey}-{referencedScopeId}|{referencedName}]]";
        });
    }

    [GeneratedRegex(@"\{task:(?<scopeId>\d+)\}")]
    private static partial Regex TaskTokenPattern();
}
