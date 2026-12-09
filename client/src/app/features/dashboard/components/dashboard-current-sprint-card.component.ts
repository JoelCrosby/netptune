import { httpResource } from '@angular/common/http';
import { Component, computed, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ClientResponse } from '@core/models/client-response';
import { EstimateType, estimateTypeUnits } from '@core/enums/estimate-type';
import { SprintBurndownReport } from '@core/models/reporting';
import { SprintDetailViewModel } from '@core/models/view-models/sprint-detail-view-model';
import { hostTimeZone } from '@core/util/dates';
import { LucideCalendarOff } from '@lucide/angular';
import { EmptyStateComponent } from '@static/components/empty-state/empty-state.component';
import { ProgressBarComponent } from '@static/components/progress-bar/progress-bar.component';
import { SprintIdentityComponent } from '@shared/components/sprint-identity/sprint-identity.component';
import { SkeletonComponent } from '@static/components/skeleton/skeleton.component';
import { SkeletonStatStripComponent } from '@static/components/skeleton/skeleton-stat-strip.component';
import {
  StatStripComponent,
  StatStripItem,
} from '@static/components/stat-strip/stat-strip.component';
import { SprintBurndownSparklineComponent } from './sprint-burndown-sparkline.component';
import { sprintBurndownResource } from '@core/resources/reporting.resource';
import { PanelComponent } from '@static/components/panel.component';
import { PanelBodyComponent } from '@static/components/panel-body.component';

@Component({
  selector: 'app-dashboard-current-sprint-card',
  imports: [
    EmptyStateComponent,
    LucideCalendarOff,
    PanelBodyComponent,
    PanelComponent,
    ProgressBarComponent,
    RouterLink,
    SkeletonComponent,
    SkeletonStatStripComponent,
    SprintBurndownSparklineComponent,
    SprintIdentityComponent,
    StatStripComponent,
  ],
  template: `
    @if (isInitialLoad()) {
      <section
        app-panel
        surface="card"
        role="status"
        i18n-aria-label="Accessible label while the current sprint loads"
        aria-label="Loading current sprint">
        <div app-panel-body divider="bottom" class="flex items-start gap-3">
          <app-skeleton class="h-9 w-9 rounded-lg" />
          <div class="flex-1">
            <app-skeleton class="h-4 w-28" />
            <app-skeleton class="mt-1 h-7 w-56" />
            <app-skeleton class="mt-1 h-5 w-48" />
          </div>
        </div>

        <app-panel-body>
          <app-skeleton class="h-9 w-32" />
          <app-skeleton class="mt-4 h-2 w-full rounded-full" />
          <app-skeleton class="mt-4 h-5 w-3/4" />
        </app-panel-body>

        <app-skeleton-stat-strip />

        @if (burndown.canRead()) {
          <app-panel-body divider="top">
            <app-skeleton class="mb-1 h-4 w-24" />
            <app-skeleton class="h-[110px] w-full" />
            <app-skeleton class="mt-2 ml-auto h-4 w-20" />
          </app-panel-body>
        }
      </section>
    } @else if (sprint(); as sprint) {
      <section app-panel surface="card">
        <header
          app-panel-body
          divider="bottom"
          class="flex flex-wrap items-start justify-between gap-x-4 gap-y-3">
          <app-sprint-identity
            class="min-w-0"
            i18n-eyebrow="Heading of the dashboard current-sprint card"
            eyebrow="Current sprint"
            [headingLevel]="2"
            [sprint]="sprint"
            [link]="['../sprints', sprint.identifier]" />

          <a
            class="text-primary shrink-0 text-sm font-medium hover:underline"
            [routerLink]="['../sprints', sprint.identifier]">
            <span i18n="Link to the current sprint">View sprint</span>
          </a>
        </header>

        <app-panel-body>
          @if (sprint.taskCount > 0) {
            <div class="flex flex-wrap items-baseline justify-between gap-x-4">
              <p
                class="flex items-baseline gap-2"
                i18n="Sprint completion. PERCENT is a whole number">
                <span
                  class="text-3xl font-semibold tracking-tight tabular-nums">
                  {{
                    progressPercent()  // i18n(ph="PERCENT")
                  }}%
                </span>
                complete
              </p>

              <p
                class="text-muted text-sm tabular-nums"
                i18n="
                  Sprint task progress. DONE is finished tasks and TOTAL the
                  total
                ">
                {{
                  sprint.doneTaskCount // i18n(ph="DONE")
                }}
                /
                {{
                  sprint.taskCount // i18n(ph="TOTAL")
                }}
                tasks
              </p>
            </div>

            <app-progress-bar class="mt-4 h-2" [value]="progressPercent()" />
          }

          @if (sprint.goal) {
            <p class="text-muted text-sm" [class.mt-4]="sprint.taskCount > 0">
              {{ sprint.goal }}
            </p>
          }
        </app-panel-body>

        <app-stat-strip [items]="stats()" />

        @if (burndownPoints().length > 1) {
          <app-panel-body class="border-border border-t">
            <app-sprint-burndown-sparkline [points]="burndownPoints()" />
            <a
              class="text-primary mt-2 block text-right text-xs font-medium hover:underline"
              [routerLink]="['../reports']"
              [queryParams]="{ sprintId: sprint.id }">
              <span i18n="Link to the sprint burndown report">
                View report →
              </span>
            </a>
          </app-panel-body>
        }
      </section>
    } @else {
      <section app-panel surface="card" class="p-6">
        <app-empty-state
          compact
          i18n-title="Empty state when no sprint is running"
          title="No active sprint."
          i18n-description="Advice shown when no sprint is running"
          description="Start a sprint to track progress here.">
          <svg emptyStateIcon lucideCalendarOff class="h-8 w-8"></svg>
        </app-empty-state>
      </section>
    }
  `,
})
export class DashboardCurrentSprintCardComponent {
  private readonly resource = httpResource<
    ClientResponse<SprintDetailViewModel | null>
  >(() => 'api/sprints/current');

  readonly sprint = computed(() => this.resource.value()?.payload ?? null);

  // Sprint report data. Fails quietly (pre-coverage sprint, no baseline, or the viewer lacks
  // reporting access) — the card still renders from the sprint stats above.
  protected readonly burndown = sprintBurndownResource(
    computed(() => this.sprint()?.id),
    signal({ unit: 'Tasks', timeZone: hostTimeZone() })
  );

  // The burndown adds a stat tile and the sparkline, so the skeleton waits for it too. A reload
  // reports 'reloading', so a refresh never brings the skeleton back.
  readonly isInitialLoad = computed(() => {
    const sprintLoading = this.resource.status() === 'loading';
    const burndownLoading = this.burndown.status() === 'loading';

    return sprintLoading || burndownLoading;
  });

  // Reading an errored resource throws, and this one is allowed to fail.
  private readonly burndownReport = computed(() => {
    return this.burndown.hasValue() ? this.burndown.value() : undefined;
  });

  readonly burndownPoints = computed(() => this.burndownReport()?.points ?? []);

  readonly progressPercent = computed(() => {
    const sprint = this.sprint();
    if (!sprint?.taskCount) return 0;
    return Math.round((sprint.doneTaskCount / sprint.taskCount) * 100);
  });

  readonly stats = computed<StatStripItem[]>(() => {
    const sprint = this.sprint();
    if (!sprint) return [];

    const tiles: StatStripItem[] = [
      {
        label: $localize`:Label shown in the interface:Remaining`,
        value: sprint.taskCount - sprint.doneTaskCount,
      },
    ];

    const report = this.burndownReport();
    if (report) {
      tiles.push({
        label: $localize`:Label shown in the interface:Scope`,
        value: scopeLabel(report),
      });
    }

    const estimate = estimateStat(sprint);
    if (estimate) {
      tiles.push(estimate);
    }

    if (tiles.length < 2) {
      tiles.push({
        label: $localize`:Label shown in the interface:Completed`,
        value: sprint.doneTaskCount,
      });
    }

    return tiles;
  });
}

function scopeLabel(report: SprintBurndownReport): string {
  const net = report.addedCount - report.removedCount;
  if (net > 0) return `${report.committedCount} (+${net})`;
  if (net < 0) return `${report.committedCount} (${net})`;
  return `${report.committedCount}`;
}

function estimateStat(sprint: SprintDetailViewModel): StatStripItem | null {
  const type = sprint.estimateType;
  const value = sprint.totalEstimateValue;

  // Story points and hours are the only numeric estimate units; t-shirt sizes are categorical.
  const isNumericUnit =
    type === EstimateType.storyPoints || type === EstimateType.hours;

  if (!isNumericUnit || value == null) return null;

  return {
    label: $localize`:Label shown in the interface:Estimate`,
    value: `${value}${estimateTypeUnits[type]}`,
  };
}
