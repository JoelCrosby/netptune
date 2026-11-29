using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Pages;

namespace Netptune.SeedData.Pages;

public static class SeedPageContent
{
    private const string Acme = "acme-corp";
    private const string StartupHub = "startup-hub";
    private const string OpenSource = "open-source";
    private const string DevOps = "devops-platform";

    public static List<PageSeed> Build(SeedContext context)
    {
        var now = context.Now;
        var platformReleaseNotes = ReleaseNotes(context, "PAT", now);
        var platformReleaseNotesWithIssues = platformReleaseNotes with
        {
            Tags = ["Feature", "Documentation"],
            ExtraRevisions = 1,
            UpdatedDaysAgo = platformReleaseNotes.CreatedDaysAgo - 1,
            Body = $"{platformReleaseNotes.Body}\n\n{PlatformKnownIssues}",
        };
        var mobileReleaseNotes = ReleaseNotes(context, "MOB", now) with
        {
            Status = PageStatus.Draft,
            Tags = ["Mobile"],
        };

        return [..AcmeTree, platformReleaseNotesWithIssues, mobileReleaseNotes, ..AcmeProjects, ..StartupHubPages, ..OpenSourcePages, ..DevOpsPages];
    }

    private const string PlatformKnownIssues = """
        ## Known issues

        - Refresh tokens issued before the release stay valid until they expire. {{user:ben}} is watching the sign-in error rate.
        - Role checks return 403 rather than 404 for hidden admin routes. Tracked as {{task:PAT-28}}.
        """;

    private static PageSeed ReleaseNotes(SeedContext context, string projectKey, DateTime now)
    {
        var sprint = CompletedSprintOf(context, projectKey);
        var createdDaysAgo = Math.Max(2, (now - sprint.CompletedAt!.Value).Days - 1);

        return new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = $"acme/release-notes/{projectKey.ToLowerInvariant()}",
            ParentKey = "acme/release-notes",
            Title = PageTemplates.ReleaseNotesTitle(sprint.Name),
            Body = ReleaseNotesBody(context, projectKey),
            CreatedDaysAgo = createdDaysAgo,
        };
    }

    private static string ReleaseNotesBody(SeedContext context, string projectKey)
    {
        var sprint = CompletedSprintOf(context, projectKey);
        var completed = context.Tasks
            .Where(task => task.Sprint == sprint && task.Status!.Category == StatusCategory.Done)
            .OrderBy(task => task.ProjectScopeId)
            .Select(task => new ReleaseNoteTask($"{task.Project!.Key}-{task.ProjectScopeId}", task.Name))
            .ToList();

        return PageTemplates.ReleaseNotes(sprint.Name, completed);
    }

    private static Sprint CompletedSprintOf(SeedContext context, string projectKey)
    {
        var project = context.ProjectByKey(projectKey);

        return context.Sprints.Single(sprint => sprint.Project == project && sprint.Status == SprintStatus.Completed);
    }

    private static PageSeed Folder(string workspaceSlug, string key, string title, int createdDaysAgo)
    {
        return new PageSeed
        {
            WorkspaceSlug = workspaceSlug,
            Key = key,
            Title = title,
            Kind = PageKind.Folder,
            Status = PageStatus.Draft,
            CreatedDaysAgo = createdDaysAgo,
        };
    }

    private static readonly PageSeed[] AcmeTree =
    [
        Folder(Acme, "acme/handbook", "Engineering handbook", 280),
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/handbook/onboarding",
            ParentKey = "acme/handbook",
            Title = "Onboarding",
            Icon = "👋",
            Tags = ["Onboarding", "Documentation"],
            CreatedDaysAgo = 70,
            UpdatedDaysAgo = 9,
            ExtraRevisions = 3,
            ReviewedDaysAgo = 5,
            Body = """
                Welcome to Acme engineering. This page is the starting point for your first two weeks. If something here is out of date, fix it or say so in #eng-help.

                ## First day

                - [ ] Get added to the `acme-corp` GitHub organisation by {{user:alice}}
                - [ ] Install the toolchain below
                - [ ] Clone `platform-api` and `mobile-app` and run both locally
                - [ ] Read {{page:acme/handbook/code-review}} and {{page:acme/handbook/branching}}

                ## Toolchain

                | Tool | Version | Notes |
                | --- | --- | --- |
                | .NET SDK | 10.0 | Pinned in `global.json` |
                | Node | 22 LTS | Use `fnm` or `nvm` |
                | Docker or Podman | Latest | Runs the local Postgres and Redis |
                | Xcode | 16 | Mobile only |

                ```bash
                git clone git@github.com:acme-corp/platform-api.git
                cd platform-api
                dotnet run --project src/Acme.AppHost
                ```

                ## First week

                1. Pair with {{user:ben}} on a small API change. Good first tasks are {{task:PAT-13}} and {{task:PAT-25}}.
                2. Join the on-call shadow rota and read {{page:acme/runbooks/incident-response}}.
                3. Ship one change to production behind a feature flag.

                ## Who to ask

                - API and data: {{user:ben}}
                - Mobile: {{user:clara}}
                - Infrastructure and access: {{user:daniel}}
                - Anything else: your onboarding buddy, or {{user:joel}}
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/handbook/code-review",
            ParentKey = "acme/handbook",
            Title = "Code review guide",
            Tags = ["Documentation"],
            CreatedDaysAgo = 64,
            ReviewedDaysAgo = 20,
            Body = """
                How we review code at Acme. The short version: small pull requests, one approving review, and the author merges.

                ## What reviewers look for

                - The change does what its task says. Every pull request names its task, for example {{task:PAT-28}}.
                - Tests cover the behaviour, not the implementation.
                - Errors are handled where they can be acted on, and logged once.
                - Nothing in the diff needs a comment to be understood.

                ## Turnaround

                | Size | Expected first review |
                | --- | --- |
                | Under 200 lines | Same working day |
                | 200 to 600 lines | Next working day |
                | Over 600 lines | Split it first |

                ## Comment prefixes

                Use `nit:` for optional suggestions and `blocking:` for anything that must change before merge. Everything else is a question.

                ## Merging

                The author merges once checks pass and one reviewer approves. Changes to authentication or billing need a second review from {{user:ben}} or {{user:alice}}. Branch names follow {{page:acme/handbook/branching}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/handbook/branching",
            ParentKey = "acme/handbook",
            Title = "Branching strategy",
            Tags = ["Documentation"],
            CreatedDaysAgo = 260,
            UpdatedDaysAgo = 200,
            ExtraRevisions = 1,
            ReviewTarget = PageReviewReason.Stale,
            Body = """
                We use trunk-based development with short-lived branches. `main` is always deployable.

                ## Branch names

                Branches are named after their task: `pat-14-soft-delete`, `mob-5-android-deep-links`. Keep them under a week old, and rebase on `main` rather than merging it in.

                ## Releases

                - The API deploys from `main` on every merge.
                - Mobile cuts a `release/x.y` branch on the Monday of release week. Only fixes are cherry-picked onto it.
                - Hotfixes go to `main` first, then get cherry-picked.

                ## Feature flags

                Unfinished work is merged behind a flag rather than kept on a branch. Flags are removed within two sprints of the feature shipping, tracked as tasks like {{task:PAT-20}}.
                """,
        },
        Folder(Acme, "acme/runbooks", "Runbooks", 240),
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/runbooks/incident-response",
            ParentKey = "acme/runbooks",
            Title = "Incident response",
            Icon = "🚨",
            Tags = ["Runbook", "Infrastructure"],
            CreatedDaysAgo = 58,
            UpdatedDaysAgo = 16,
            ExtraRevisions = 2,
            Body = """
                > [!WARNING]
                > Read the whole runbook before starting. If customers are affected, declare the incident first and investigate second.

                ## When to use this

                Any alert that pages the on-call engineer, or any report of customers unable to sign in, load boards or save tasks.

                ## Severity

                | Level | Example | Response |
                | --- | --- | --- |
                | SEV1 | API down, data loss | Page the incident lead, status page within 15 minutes |
                | SEV2 | One feature broken for everyone | On-call handles it, status page within 30 minutes |
                | SEV3 | Degraded for some customers | Next working day |

                ## Steps

                1. Acknowledge the page and post in #incidents: what you see, and the severity.
                2. Check the health endpoints from {{task:PAT-16}}. If `/health/ready` fails, go to step 4.
                3. Compare the error rate and latency panels on the API dashboard with the last deploy time.
                4. If the last deploy is the likely cause, roll it back before investigating further.
                5. If the database is unhealthy, follow {{page:acme/runbooks/database-restore}}.
                6. Post an update every 30 minutes until resolved, even when nothing has changed.

                {{image:incident-latency}}

                ## Rollback

                ```bash
                # roll the API back to the previous release
                kubectl -n platform rollout undo deployment/platform-api
                kubectl -n platform rollout status deployment/platform-api

                # the postmortem template links its task as [[task:PAT-16]]; fill it in afterwards
                ```

                ## After the incident

                - [ ] Write the timeline while it is fresh
                - [ ] Create follow-up tasks and link them here
                - [ ] Book a review within five working days with {{user:daniel}}
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/runbooks/rotating-secrets",
            ParentKey = "acme/runbooks",
            Title = "Rotating secrets",
            Tags = ["Runbook", "Security"],
            CreatedDaysAgo = 150,
            UpdatedDaysAgo = 120,
            ExtraRevisions = 1,
            ReviewTarget = PageReviewReason.Unvisited,
            Body = """
                How to rotate the API signing keys, database passwords and third-party tokens without downtime.

                ## Before you start

                - Rotations happen on Tuesdays, never on a release day.
                - You need the `secrets-admin` role. Ask {{user:daniel}} if you do not have it.

                ## Steps

                1. Create the new secret alongside the old one. Both stay valid during the overlap.
                2. Deploy the services that read it. They accept both values and prefer the new one.
                3. Watch the authentication error rate for 30 minutes.
                4. Revoke the old secret.
                5. Note the rotation date in the table below.

                | Secret | Owner | Rotate every |
                | --- | --- | --- |
                | API signing key | Platform | 90 days |
                | Postgres app password | Infrastructure | 180 days |
                | Stripe webhook secret | Platform | 365 days |

                ## Rollback

                If error rates rise after step 2, redeploy the previous release. The old secret stays valid until step 4. Rotating customer API keys is a separate feature, tracked in {{task:PAT-1}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/runbooks/database-restore",
            ParentKey = "acme/runbooks",
            Title = "Database restore",
            Status = PageStatus.Draft,
            Tags = ["Runbook"],
            CreatedDaysAgo = 30,
            Body = """
                Restoring the primary Postgres database from a nightly snapshot or to a point in time. Still being written, so check with {{user:daniel}} before relying on it.

                ## Steps

                1. Freeze writes by scaling the API to zero replicas.
                2. Pick the restore point. Point-in-time recovery covers the last 7 days.
                3. Restore into a new instance, never over the existing one.
                4. Run the smoke queries below against the new instance.
                5. Point the connection string at the new instance and scale the API back up.

                ```sql
                select count(*) from tasks where created_at > now() - interval '1 day';
                select max(occurred_at) from event_records;
                ```

                ## Open questions

                - [ ] How long does a full restore take at the current database size?
                - [ ] Who signs off before writes are switched back on?

                Called from {{page:acme/runbooks/incident-response}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/runbooks/legacy-deploy",
            ParentKey = "acme/runbooks",
            Title = "Legacy VM deploy checklist",
            Tags = ["Runbook"],
            CreatedDaysAgo = 175,
            ArchivedAfterLinking = true,
            Body = """
                Deploy checklist for the old VM fleet, from before the move to Kubernetes.

                ## Steps

                1. SSH to the bastion and run the deploy script against each VM in turn.
                2. Check the load balancer health page after each one.
                3. Post the release number in #deploys.
                """,
        },
        Folder(Acme, "acme/decisions", "Decisions", 120),
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/decisions/adr-001",
            ParentKey = "acme/decisions",
            Title = "ADR-001: PostgreSQL for the event ledger",
            Tags = ["Decision", "Backend"],
            CreatedDaysAgo = 110,
            ReviewedDaysAgo = 30,
            Body = """
                **Status:** Accepted. **Deciders:** {{user:alice}}, {{user:ben}}

                ## Context

                Task history, sprint reports and the activity feed each kept their own copy of what changed. They disagreed, and fixing one did not fix the others. We need one append-only record that every reader projects from. The options were a dedicated event store, Kafka, or a table in the Postgres database we already run.

                ## Decision

                Store events in an `event_records` table in the main database, written in the same transaction as the change. Readers build their own projections from it. Event sourcing the task status history ({{task:PAT-24}}) is the first consumer.

                ## Consequences

                - No new infrastructure to run, back up or monitor.
                - Writing the event and the change together means no event is lost and none is invented.
                - The table grows without bound. Retention for audit-only events is a follow-up.
                - Projections that replay everything will be slow, and we accept that for now.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/decisions/adr-002",
            ParentKey = "acme/decisions",
            Title = "ADR-002: Cursor pagination for list endpoints",
            Tags = ["Decision", "Backend", "Performance"],
            CreatedDaysAgo = 45,
            Body = """
                **Status:** Accepted. **Deciders:** {{user:ben}}, {{user:emma}}

                ## Context

                Several list endpoints return every row ({{task:PAT-4}}). Offset pagination was tried on the task list and skipped or repeated rows when tasks were created while a client paged through. The mobile app also needs stable pages for its offline cache ({{task:MOB-3}}).

                ## Decision

                All list endpoints use cursor pagination. The cursor encodes the sort key and the row id, and is opaque to clients. Page size defaults to 50 and is capped at 200.

                | Endpoint | Sort key | Status |
                | --- | --- | --- |
                | `GET /tasks` | `updated_at, id` | Done |
                | `GET /comments` | `created_at, id` | Done |
                | `GET /activity` | `occurred_at, id` | In progress |

                ## Consequences

                - Clients cannot jump straight to page 7. Nobody has asked for that.
                - Batch GET ({{task:PAT-30}}) uses the same cursor format.
                - The public API docs need a pagination section, tracked on {{page:acme/projects/platform-api}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/decisions/adr-003",
            ParentKey = "acme/decisions",
            Title = "ADR-003: Offline sync conflict resolution",
            Status = PageStatus.Draft,
            Tags = ["Decision", "Mobile"],
            CreatedDaysAgo = 12,
            Body = """
                **Status:** Proposed. **Author:** {{user:clara}}

                ## Context

                With offline mode ({{task:MOB-3}}), a task can be edited on a phone and on the web before the phone reconnects. Today the last write wins, which is how {{task:MOB-25}} produced duplicate tasks.

                ## Options

                1. Last write wins per task, as today.
                2. Last write wins per field, using the server's revision number.
                3. Keep both versions and ask the user.

                ## Proposed decision

                Option 2. Most conflicts touch different fields, so merging per field resolves them without asking. When both sides changed the same field, the server value wins and the app shows a notice.

                ## Open questions

                - [ ] Do descriptions merge per field or per paragraph?
                - [ ] How long does the app keep changes the server rejected?
                """,
        },
        Folder(Acme, "acme/release-notes", "Release notes", 100),
    ];

    private static readonly PageSeed[] AcmeProjects =
    [
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/projects/platform-api",
            ProjectKey = "PAT",
            Title = "Platform API overview",
            Icon = "🧭",
            Tags = ["Backend", "Documentation"],
            CreatedDaysAgo = 80,
            UpdatedDaysAgo = 6,
            ExtraRevisions = 3,
            Body = """
                The Platform API serves the web client, the mobile app and customer integrations. This page tracks where it is going this quarter.

                ## Goal

                Make the public API safe to hand to integration partners: authenticated with scoped keys, documented, rate limited and predictable under retries.

                ## Progress

                - {{done:PAT-3}} {{task:PAT-3}}
                - {{done:PAT-1}} {{task:PAT-1}}
                - {{done:PAT-12}} {{task:PAT-12}}
                - {{done:PAT-9}} {{task:PAT-9}}
                - {{done:PAT-8}} {{task:PAT-8}}
                - {{done:PAT-2}} {{task:PAT-2}}

                ## Known gaps

                - Webhook deliveries give up after the first failure until {{task:PAT-10}} lands.
                - Error responses are not consistent yet. {{task:PAT-28}} moves them to RFC 9457, and the codes are listed in {{page:acme/projects/platform-api/errors}}.
                - Pagination is decided in {{page:acme/decisions/adr-002}} but not finished everywhere.

                ## Log

                - **Week 1:** Scope agreed with {{user:alice}}. Authentication work goes first.
                - **Week 3:** Refresh token rotation shipped, see {{page:acme/release-notes/pat}}.
                - **Week 5:** Rate limiting design reviewed. Sliding window in Redis chosen over a token bucket.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/projects/platform-api/errors",
            ParentKey = "acme/projects/platform-api",
            Title = "API error catalogue",
            Status = PageStatus.Draft,
            Tags = ["Backend"],
            CreatedDaysAgo = 20,
            Body = """
                Every error the public API returns, with its code and what a client should do. Moving to RFC 9457 problem details in {{task:PAT-28}}.

                {{image:error-catalogue-checkout}}

                ## Authentication

                | Code | HTTP | Meaning | Client action |
                | --- | --- | --- | --- |
                | `auth.token_expired` | 401 | Access token expired | Refresh and retry once |
                | `auth.key_revoked` | 401 | API key was revoked | Stop and ask the workspace admin |
                | `auth.forbidden` | 403 | Role does not allow this | Do not retry |

                ## Limits

                | Code | HTTP | Meaning | Client action |
                | --- | --- | --- | --- |
                | `rate.limited` | 429 | Too many requests for this key | Wait for `Retry-After` |
                | `payload.too_large` | 413 | Body over the upload limit | Upload through a pre-signed URL |

                The upload limit comes from {{task:PAT-33}}.

                ## To do

                - [ ] Validation errors from {{task:PAT-13}}
                - [ ] Webhook signature failures from {{task:PAT-34}}
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/projects/mobile-release",
            ProjectKey = "MOB",
            Title = "Mobile App release checklist",
            Icon = "📱",
            Tags = ["Mobile", "Testing"],
            CreatedDaysAgo = 50,
            ReviewedDaysAgo = 3,
            Body = """
                Run through this for every store release. Copy it into the release task and tick it off there.

                ## A week before

                - [ ] Cut `release/x.y` from `main`, as described in {{page:acme/handbook/branching}}
                - [ ] Freeze strings and send them for translation
                - [ ] Check crash-free sessions are above 99.5% on the current release ({{task:MOB-30}})

                ## Release day

                1. Run the UI automation suite ({{task:MOB-36}}) on both platforms.
                2. Smoke test sign-in, offline edits and push notifications on a real device.
                3. Submit to both stores. Notes for the reviewers are in {{page:acme/projects/mobile-release/store-notes}}.
                4. Roll out to 10% on Android and use a phased release on iOS.

                ## After release

                - [ ] Watch crash reports for 48 hours
                - [ ] Go to 100% if nothing new appears
                - [ ] Post the release in #mobile with a link to its release notes
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/projects/mobile-release/store-notes",
            ParentKey = "acme/projects/mobile-release",
            Title = "Store submission notes",
            Status = PageStatus.Draft,
            Tags = ["Mobile"],
            CreatedDaysAgo = 18,
            Body = """
                Notes for App Store and Play Store review. Reviewers need a demo account; ask {{user:clara}} for the current one rather than writing it here.

                ## App Store

                - Background refresh is only used for sync ({{task:MOB-1}}). Say so in the review notes or the build gets rejected.
                - Biometric sign-in falls back to the device passcode ({{task:MOB-2}}).

                ## Play Store

                - Declare the background sync from {{task:MOB-16}} in the data safety form.
                - Keep the download under the size target from {{task:MOB-13}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = Acme,
            Key = "acme/q4-planning",
            Title = "Q4 planning notes",
            Tags = ["Feature"],
            CreatedDaysAgo = 25,
            ReviewTarget = PageReviewReason.BrokenLinks,
            Body = """
                Notes from the Q4 planning session with {{user:joel}}, {{user:alice}}, {{user:ben}} and {{user:clara}}.

                ## Themes

                1. A partner-ready API: keys, limits and docs. Tracked on {{page:acme/projects/platform-api}}.
                2. Offline-first mobile ({{task:MOB-3}}, {{task:MOB-16}}).
                3. Fewer pages for the on-call engineer.

                ## Decisions

                - Retire the VM deploy path once the last service moves. Until then {{page:acme/runbooks/legacy-deploy}} stays the reference.
                - No new endpoints without OpenAPI docs ({{task:PAT-8}}).

                ## Actions

                - [ ] {{user:alice}} to confirm the partner launch date
                - [ ] {{user:clara}} to write up the sync conflict options
                """,
        },
    ];

    private static readonly PageSeed[] StartupHubPages =
    [
        new PageSeed
        {
            WorkspaceSlug = StartupHub,
            Key = "hub/metrics",
            ProjectKey = "DSH",
            Title = "Metric definitions",
            Tags = ["Documentation"],
            CreatedDaysAgo = 62,
            ReviewedDaysAgo = 8,
            Body = """
                One definition for every number on the dashboard. If two charts disagree, one of them is not using this page.

                ## Active users

                A user is active on a day when they load any dashboard page while signed in. Weekly active users count distinct users over the trailing seven days, not calendar weeks ({{task:DSH-35}}).

                ## Revenue

                | Metric | Definition | Source |
                | --- | --- | --- |
                | MRR | Active subscription prices, normalised to a month | Billing export |
                | Net revenue retention | MRR today from customers who paid 12 months ago, over their MRR then | Billing export |
                | Trial conversion | Paid sign-ups over trial starts in the same cohort | Product events |

                ## Known gaps

                - The funnel report double-counts users who restart a trial ({{task:DSH-7}}).
                - Cohort retention ({{task:DSH-6}}) groups by sign-up week. {{user:emma}} wants first-activity week instead.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = StartupHub,
            Key = "hub/dashboard-roadmap",
            ProjectKey = "DSH",
            Title = "Dashboard roadmap",
            Tags = ["Feature"],
            CreatedDaysAgo = 40,
            Body = """
                ## Goal

                Give the leadership team one page they trust for the Monday review, without anyone exporting to a spreadsheet first.

                ## Progress

                - {{done:DSH-1}} {{task:DSH-1}}
                - {{done:DSH-4}} {{task:DSH-4}}
                - {{done:DSH-9}} {{task:DSH-9}}
                - {{done:DSH-16}} {{task:DSH-16}}

                ## Known gaps

                - A few numbers still disagree with finance. Definitions live in {{page:hub/metrics}}.
                - No alerting yet. {{task:DSH-28}} adds thresholds to the KPI cards.

                ## Log

                - **Sprint 1:** Metric definitions agreed with {{user:ben}}.
                - **Sprint 2:** Saved layouts in review. The executive view is specified in {{page:hub/dashboard-roadmap/exec-spec}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = StartupHub,
            Key = "hub/dashboard-roadmap/exec-spec",
            ParentKey = "hub/dashboard-roadmap",
            Title = "Executive reporting spec",
            Status = PageStatus.Draft,
            Tags = ["Feature"],
            CreatedDaysAgo = 15,
            Body = """
                ## Goals

                - One screen covering revenue, product usage and customer health
                - Loads in under two seconds on the office TV ({{task:DSH-24}})

                ## Non-goals

                - Editing data from the dashboard
                - Per-team breakdowns, which come next quarter

                ## Requirements

                - [ ] Period comparison on every tile ({{task:DSH-17}})
                - [ ] Sparkline summary tiles ({{task:DSH-26}})
                - [ ] Financial panels hidden from members without the finance role ({{task:DSH-33}})

                ## Linked tasks

                Owned by {{user:alice}}, with a design review from {{user:daniel}} before the build starts.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = StartupHub,
            Key = "hub/launch-checklist",
            ProjectKey = "MKT",
            Title = "Landing page launch checklist",
            Tags = ["Frontend", "Performance"],
            CreatedDaysAgo = 33,
            Body = """
                Run before any landing page goes live.

                ## Checks

                1. Lighthouse mobile performance above 90 ({{task:MKT-4}}).
                2. Open Graph tags and image present ({{task:MKT-9}}, {{task:MKT-36}}).
                3. The canonical link points at the page itself ({{task:MKT-2}}).
                4. The cookie banner shows for EU visitors ({{task:MKT-7}}).
                5. Every call to action carries the referral parameter ({{task:MKT-12}}).

                ```bash
                npx lighthouse https://startuphub.example/new-page --preset=desktop --only-categories=performance
                ```

                ## Sign-off

                Marketing signs off the copy and {{user:finn}} signs off the build.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = StartupHub,
            Key = "hub/brand-voice",
            Title = "Brand voice",
            Icon = "🗣️",
            Tags = ["Documentation"],
            CreatedDaysAgo = 55,
            Body = """
                How Startup Hub sounds, on the site and in the product.

                ## Principles

                - Plain words over clever ones.
                - Say what the product does, then why it matters.
                - No exclamation marks in product copy.

                ## Examples

                | Instead of | Write |
                | --- | --- |
                | Supercharge your workflow | See every metric in one place |
                | Leverage actionable insights | Find out which pages convert |

                Questions go to {{user:emma}}. Launch pages follow {{page:hub/launch-checklist}}.
                """,
        },
    ];

    private static readonly PageSeed[] OpenSourcePages =
    [
        Folder(OpenSource, "oss/guides", "Guides", 140),
        new PageSeed
        {
            WorkspaceSlug = OpenSource,
            Key = "oss/guides/contributing",
            ParentKey = "oss/guides",
            Title = "Contributing",
            Icon = "🤝",
            Tags = ["Documentation", "Onboarding"],
            CreatedDaysAgo = 72,
            Body = """
                Thanks for helping. This guide covers both the CLI and the component library.

                ## Getting started

                ```bash
                git clone https://github.com/open-source-tools/cli.git
                cd cli
                make test
                ```

                ## Finding something to work on

                Issues labelled "good first issue" are small and well described. Recent examples are {{task:CLI-14}} and {{task:CMP-11}}. Comment on the task before starting so two people do not pick up the same one.

                ## Pull requests

                - One change per pull request.
                - Add or update tests. The CLI has end-to-end tests ({{task:CLI-6}}) and components have Storybook stories.
                - Use conventional commits so the changelog builds itself ({{task:CLI-29}}).

                Maintainers are {{user:joel}} and {{user:clara}}. Releases follow {{page:oss/guides/release-process}}.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = OpenSource,
            Key = "oss/guides/release-process",
            ParentKey = "oss/guides",
            Title = "Release process",
            Tags = ["Runbook"],
            CreatedDaysAgo = 68,
            Body = """
                How a new version of the CLI is cut and published.

                ## Steps

                1. Make sure `main` is green and the changelog has an entry for every merged change.
                2. Run the release script with the new version number.
                3. The pipeline builds binaries for Linux, macOS and Windows and attaches them to the GitHub release.
                4. The Homebrew and Winget manifests update on their own ({{task:CLI-7}}).
                5. Announce the release in the discussions forum.

                ```bash
                ./scripts/release.sh 2.4.0
                ```

                ## Rollback

                Delete the GitHub release and its tag, then revert the manifest pull requests. Anyone who already updated can pin the previous version.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = OpenSource,
            Key = "oss/cli-reference",
            ProjectKey = "CLI",
            Title = "CLI command reference",
            Tags = ["Documentation"],
            CreatedDaysAgo = 48,
            Body = """
                Every command and its common flags. The full detail lives in the man page ({{task:CLI-16}}); this is the readable summary.

                ## Global flags

                | Flag | Meaning |
                | --- | --- |
                | `--workspace` | Override the workspace for one command |
                | `--json` | Machine-readable output |
                | `--quiet` | Errors only |
                | `--no-color` | Plain output for CI logs |

                The workspace override came from {{task:CLI-25}} and JSON output from {{task:CLI-9}}.

                ## Commands

                - `init` creates a config file in the current directory.
                - `sync` pulls workspace data into the local cache.
                - `doctor` checks the setup and explains what is wrong ({{task:CLI-34}}).
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = OpenSource,
            Key = "oss/a11y-checklist",
            ProjectKey = "CMP",
            Title = "Component accessibility checklist",
            Tags = ["Accessibility"],
            CreatedDaysAgo = 36,
            Body = """
                A component ships only when it passes this list. Written with {{user:alice}} after the audit in {{task:CMP-36}}.

                ## Keyboard

                - [ ] Every interactive part is reachable with Tab
                - [ ] Escape closes overlays and returns focus ({{task:CMP-16}})
                - [ ] Arrow keys move within menus and lists ({{task:CMP-3}})

                ## Screen readers

                - [ ] Status changes are announced through a live region ({{task:CMP-6}})
                - [ ] Icon-only buttons have an accessible name

                ## Visual

                - [ ] Works in Windows high-contrast mode ({{task:CMP-31}})
                - [ ] Right-to-left layouts mirror correctly ({{task:CMP-14}})
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = OpenSource,
            Key = "oss/v3-roadmap",
            Title = "v3 roadmap",
            Status = PageStatus.Draft,
            Tags = ["Feature", "Breaking-Change"],
            CreatedDaysAgo = 10,
            Body = """
                Early thoughts on the next major version. Not ready to share outside the maintainers.

                ## Candidates

                - A plugin system for third-party commands ({{task:CLI-17}})
                - Codemods for breaking component API changes ({{task:CMP-27}})
                - Dropping Node 18 support

                What exists today is in {{page:oss/cli-reference}}.
                """,
        },
    ];

    private static readonly PageSeed[] DevOpsPages =
    [
        Folder(DevOps, "ops/runbooks", "Runbooks", 160),
        new PageSeed
        {
            WorkspaceSlug = DevOps,
            Key = "ops/runbooks/node-drain",
            ParentKey = "ops/runbooks",
            Title = "Draining a Kubernetes node",
            Tags = ["Runbook", "Infrastructure"],
            CreatedDaysAgo = 77,
            Body = """
                Use this before patching or replacing a worker node.

                ## Steps

                1. Check the node's pods have disruption budgets ({{task:INF-8}}). Without one, a drain can take a service down.
                2. Cordon the node so nothing new is scheduled on it.
                3. Drain it, skipping daemon sets.
                4. Wait for the replacement pods to be ready on other nodes.
                5. Patch or terminate the node.

                ```bash
                kubectl cordon ip-10-0-3-17
                kubectl drain ip-10-0-3-17 --ignore-daemonsets --delete-emptydir-data --timeout=10m
                ```

                ## Rollback

                `kubectl uncordon` puts the node back into service. Pods do not move back on their own.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = DevOps,
            Key = "ops/runbooks/vault-rotation",
            ParentKey = "ops/runbooks",
            Title = "Vault dynamic secrets",
            Status = PageStatus.Draft,
            Tags = ["Runbook", "Security"],
            CreatedDaysAgo = 14,
            Body = """
                Draft for the new rotation pipeline ({{task:INF-34}}). It replaces the manual steps once secrets move to Vault ({{task:INF-13}}).

                ## Steps

                1. Enable the database secrets engine for the environment.
                2. Create a role with a one-hour lease.
                3. Switch the service account to request credentials from Vault at start-up.

                ## Open questions

                - [ ] What happens to long-running jobs when a lease expires?
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = DevOps,
            Key = "ops/cluster-architecture",
            ProjectKey = "INF",
            Title = "Cluster architecture",
            Icon = "🏗️",
            Tags = ["Decision", "Infrastructure"],
            CreatedDaysAgo = 85,
            UpdatedDaysAgo = 7,
            ExtraRevisions = 2,
            ReviewedDaysAgo = 4,
            Body = """
                How the production clusters are laid out, and why. Owned by {{user:daniel}}.

                ## Context

                We run one production cluster per region. Each cluster runs every service, so a region can fail over without depending on another.

                ## Layout

                | Pool | Instance type | Runs |
                | --- | --- | --- |
                | system | 2 vCPU, 8 GB | Ingress, cert-manager, monitoring agents |
                | general | 4 vCPU, 16 GB | API and workers |
                | batch | Spot, 8 vCPU | Nightly jobs and exports |

                Nodes are provisioned by Karpenter ({{task:INF-16}}) and spread across three zones ({{task:INF-32}}).

                ## Decision

                Deployments go through Argo CD from the infrastructure repository ({{task:INF-9}}). Nobody applies manifests by hand in production.

                ## Consequences

                - Drift shows up in Argo CD instead of in an incident.
                - Emergency changes still go through a pull request. {{page:ops/runbooks/node-drain}} covers the one manual operation we allow.
                """,
        },
        new PageSeed
        {
            WorkspaceSlug = DevOps,
            Key = "ops/alert-catalogue",
            ProjectKey = "MON",
            Title = "Alert catalogue",
            Tags = ["Infrastructure", "Performance"],
            CreatedDaysAgo = 52,
            Body = """
                Every alert that can page someone, and where its runbook lives. Alerts without a runbook are tracked in {{task:INF-24}}.

                | Alert | Severity | Runbook |
                | --- | --- | --- |
                | API error budget burn | Page | Incident response |
                | Worker node memory high | Page | Draining a Kubernetes node |
                | Nightly job missed | Ticket | Job server logs |
                | Loki receiver dropping events | Ticket | Logging pipeline |

                ## Where the alerts came from

                - Error budget burn: {{task:MON-1}}
                - Worker node memory: {{task:MON-17}}
                - Nightly job: {{task:MON-13}}
                - Loki receiver: {{task:MON-24}}

                ## Routing

                Critical alerts go to PagerDuty ({{task:MON-4}}) and everything else opens a ticket. Maintenance windows silence alerts automatically ({{task:MON-10}}).

                Questions go to {{user:emma}}. For node problems, start with {{page:ops/runbooks/node-drain}}.
                """,
        },
    ];
}
