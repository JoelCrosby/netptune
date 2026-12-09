import { Component, computed, effect, inject } from '@angular/core';
import { PinnedTask, TaskPin } from '@core/models/task-pin';
import { pinnedTasksResource } from '@core/resources/task-pin.resource';
import { DialogService } from '@core/services/dialog.service';
import { PinCommandsService } from '@core/services/pin-commands.service';
import { CurrentWorkspaceService } from '@core/services/current-workspace.service';
import { SessionService } from '@core/services/session.service';
import { BrowserSettingsService } from '@core/settings/browser-settings.service';
import { pinnedTaskFilter } from '@core/util/pinned-task-filter';
import { TaskDetailDialogComponent } from '@entry/dialogs/task-detail-dialog/task-detail-dialog.component';
import { LucidePin } from '@lucide/angular';
import { PinnedTaskRowComponent } from '@shared/components/pinned-task-row/pinned-task-row.component';
import { PanelComponent } from '@static/components/panel.component';
import { PanelHeaderComponent } from '@static/components/panel-header.component';
import { SkeletonComponent } from '@static/components/skeleton/skeleton.component';
import { SkeletonRowListComponent } from '@static/components/skeleton/skeleton-row-list.component';
import { TabGroupComponent } from '@static/components/tab-group/tab-group.component';

@Component({
  selector: 'app-dashboard-pinned-card',
  imports: [
    PanelComponent,
    PanelHeaderComponent,
    PinnedTaskRowComponent,
    SkeletonComponent,
    SkeletonRowListComponent,
    TabGroupComponent,
  ],
  host: { '[class.hidden]': '!skeletonRowCount() && !pinnedTasks().length' },
  template: `
    @if (skeletonRowCount()) {
      <app-panel
        surface="card"
        role="status"
        i18n-aria-label="Accessible label while the pinned tasks load"
        aria-label="Loading pinned tasks">
        <app-panel-header
          density="comfortable"
          [icon]="pinIcon"
          i18n-heading="Heading of the dashboard card listing pinned tasks"
          heading="Pinned"
          i18n-description="
            Description of the dashboard card listing pinned tasks
          "
          description="Tasks you and your team are keeping in view">
          <app-skeleton panelHeaderActions class="h-9 w-56 rounded-lg" />
        </app-panel-header>

        <app-skeleton-row-list [rows]="skeletonRowCount()" />
      </app-panel>
    } @else if (pinnedTasks().length) {
      <app-panel surface="card">
        <app-panel-header
          density="comfortable"
          [icon]="pinIcon"
          i18n-heading="Heading of the dashboard card listing pinned tasks"
          heading="Pinned"
          i18n-description="
            Description of the dashboard card listing pinned tasks
          "
          description="Tasks you and your team are keeping in view">
          <app-tab-group
            panelHeaderActions
            variant="island"
            [tabs]="filter.tabs()"
            [(value)]="filter.filter" />
        </app-panel-header>

        @for (
          pinned of filter.visible();
          track pinned.task.id;
          let first = $first
        ) {
          <app-pinned-task-row
            [class.border-t]="!first"
            [class.border-border]="!first"
            [pinned]="pinned"
            [showAction]="!isPublicViewer()"
            (opened)="onTaskClicked(pinned)"
            (unpinned)="onUnpinClicked($event)" />
        }
      </app-panel>
    }
  `,
})
export class DashboardPinnedCardComponent {
  private readonly pinsRef = pinnedTasksResource();
  private readonly pinCommands = inject(PinCommandsService);
  private readonly dialog = inject(DialogService);

  protected readonly isPublicViewer = inject(SessionService).isPublicViewer;

  protected readonly pinIcon = LucidePin;

  private readonly settings = inject(BrowserSettingsService);
  private readonly workspaceSlug = inject(CurrentWorkspaceService).slug;

  // The resource has a default value, so the first load shows as 'loading' rather than as no value.
  private readonly isInitialLoad = computed(
    () => this.pinsRef.status() === 'loading'
  );

  protected readonly skeletonRowCount = computed(() => {
    const isInitialLoad = this.isInitialLoad();
    if (!isInitialLoad) return 0;

    const slug = this.workspaceSlug() ?? '';

    return this.settings.get('dashboard.pinnedCount')?.[slug] ?? 3;
  });

  protected readonly pinnedTasks = computed(() => this.pinsRef.value() ?? []);

  protected readonly filter = pinnedTaskFilter(this.pinnedTasks);

  constructor() {
    effect(() => {
      const isResolved = this.pinsRef.status() === 'resolved';
      if (!isResolved) return;

      // Mid-switch the response can belong to the previous workspace, so a pin's own workspace wins.
      const pinned = this.pinnedTasks();
      const slug = pinned[0]?.task.workspaceKey ?? this.workspaceSlug();
      if (!slug) return;

      this.settings.update('dashboard.pinnedCount', (bySlug) => {
        return { ...bySlug, [slug]: pinned.length };
      });
    });
  }

  protected onUnpinClicked(pin: TaskPin) {
    this.pinCommands.unpin(pin);
  }

  protected onTaskClicked(pinned: PinnedTask) {
    this.dialog.open(TaskDetailDialogComponent, {
      width: TaskDetailDialogComponent.width,
      height: TaskDetailDialogComponent.height,
      data: { systemId: pinned.task.systemId },
      autoFocus: false,
    });
  }
}
