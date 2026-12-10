import { NgClass } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { hasPermission } from '@core/auth/has-permission';
import { TooltipDirective } from '@app/static/directives/tooltip.directive';
import { EstimateType, formatEstimate } from '@core/enums/estimate-type';
import {
  TaskPriority,
  taskPriorityCardColors,
  taskPriorityColors,
  taskPriorityLabels,
} from '@core/enums/task-priority';
import { Selected } from '@core/models/selected';
import { StatusCategory } from '@core/models/status';
import { BoardViewTask } from '@core/models/view-models/board-view';
import { BoardSelectionService } from '@core/services/board-selection.service';
import { pinScopeMarkerLabel } from '@core/util/pin-scope';
import { BoardCardField } from '@boards/util/board-card-display';
import { PERMISSIONS } from '@app/core/auth/permissions';
import {
  LucideCheck,
  LucideFlag,
  LucideKanban,
  LucideMessageSquareText,
  LucidePaperclip,
  LucidePin,
} from '@lucide/angular';
import { TaskReviewRunsService } from '@core/services/task-review-runs.service';
import { aiReviewRunningLabel } from '@core/util/ai-review-copy';
import { AvatarComponent } from '@static/components/avatar/avatar.component';
import { BadgeComponent } from '@static/components/badge/badge.component';
import { BusyMarkerComponent } from '@static/components/busy-marker.component';
import { SprintBadgeComponent } from '@static/components/sprint-badge.component';
import { TaskScopeIdComponent } from '@static/components/task-scope-id.component';
import { TaskFlagBadgeComponent } from '@static/components/task-flag-badge.component';
import { SelectionCheckboxComponent } from '@static/components/checkbox/selection-checkbox.component';

@Component({
  selector: 'app-board-group-card',
  styles: [
    `
      @keyframes selection-checkbox-in {
        from {
          opacity: 0;
          transform: scale(0.85);
        }
        to {
          opacity: 1;
          transform: scale(1);
        }
      }

      .selection-checkbox {
        animation: selection-checkbox-in 140ms ease-out;
      }

      @media (prefers-reduced-motion: reduce) {
        .selection-checkbox {
          animation: none;
        }
      }
    `,
  ],
  imports: [
    AvatarComponent,
    BadgeComponent,
    BusyMarkerComponent,
    TaskScopeIdComponent,
    LucideFlag,
    LucideCheck,
    LucideMessageSquareText,
    LucidePaperclip,
    LucideKanban,
    NgClass,
    TooltipDirective,
    SprintBadgeComponent,
    TaskFlagBadgeComponent,
    SelectionCheckboxComponent,
    LucidePin,
  ],
  template: `
    <div
      class="border-border bg-board-group-card relative mb-[.3rem] flex flex-col items-start overflow-hidden rounded-sm border p-2! text-[14px] tracking-[.1px] shadow-sm"
      [class.min-h-24]="hiddenFields().size === 0"
      [ngClass]="cardClasses()">
      @if (selectionActive()) {
        <div
          class="selection-checkbox absolute top-1 right-1 z-10 flex items-center rounded-[4px] p-1"
          (click)="onCheckboxClicked($event)">
          <span
            class="bg-board-group-card absolute inset-0 rounded-[4px]"></span>
          <span
            class="absolute inset-0 rounded-[4px]"
            [ngClass]="overlayClasses()"></span>

          <app-selection-checkbox
            class="relative"
            [checked]="!!task().selected"
            i18n-label="Accessible label for the board card selection checkbox"
            label="Select task" />
        </div>
      }

      @if (pinned() && !selectionActive()) {
        <svg
          lucidePin
          class="text-primary absolute top-2 right-2 z-10 h-3.5 w-3.5 fill-current"
          [appTooltip]="pinLabel()"></svg>
        <span class="sr-only">{{ pinLabel() }}</span>
      }

      <div class="mb-0 leading-[1.4rem] select-none" [class.pr-6]="pinned()">
        {{ task().name }}
      </div>

      @if (showChips()) {
        <div class="mt-4 flex flex-row flex-wrap">
          @if (showSprint()) {
            <app-sprint-badge
              class="my-[.2rem] mr-[.2rem] ml-0"
              [name]="task().sprintName!"
              [status]="task().sprintStatus" />
          }

          @if (show().tags) {
            @for (tag of task().tags; track tag) {
              <div
                class="bg-primary/10 my-[.2rem] mr-[.2rem] ml-0 rounded-[4px] px-[.4rem] py-[.2rem] select-none">
                {{ tag }}
              </div>
            }
          }
        </div>
      }

      <div class="mt-2 flex w-full flex-row items-center justify-between">
        <div class="flex items-center gap-2">
          @if (show().scopeId) {
            <app-task-scope-id [id]="task().systemId" />
          }

          @if (show().comments && task().hasComments) {
            <svg
              lucideMessageSquareText
              class="text-muted h-4 w-4"
              i18n-appTooltip="
                Tooltip on the icon marking a task that has comments
              "
              appTooltip="Has comments"></svg>
            <span
              class="sr-only"
              i18n="Screen reader text marking a task that has comments"
              >Has comments</span
            >
          }

          @if (show().files && task().hasFiles) {
            <svg
              lucidePaperclip
              class="text-muted h-4 w-4"
              i18n-appTooltip="
                Tooltip on the icon marking a task that has files attached
              "
              appTooltip="Has files"></svg>
            <span
              class="sr-only"
              i18n="Screen reader text marking a task that has files attached"
              >Has files</span
            >
          }

          @if (show().flags && readFlags()) {
            <app-task-flag-badge [count]="task().flagCount" />
          }

          @if (show().boards && onMultipleBoards()) {
            <svg
              lucideKanban
              class="text-muted h-4 w-4"
              [appTooltip]="boardCountLabel()"></svg>
            <span class="sr-only">{{ boardCountLabel() }}</span>
          }

          @if (task().statusCategory === statusCategory.done) {
            <svg lucideCheck class="text-green-500"></svg>
          }

          @if (reviewRunning()) {
            <app-busy-marker [label]="reviewRunningLabel" />
          }
        </div>

        <div class="flex items-center gap-4">
          @if (show().estimate && estimateLabel()) {
            <app-badge shape="rounded">
              {{ estimateLabel() }}
            </app-badge>
          }

          @if (show().priority && priorityVisible()) {
            <span
              class="flex items-center gap-1 text-xs font-medium"
              [ngClass]="priorityColor()"
              [title]="priorityLabel()"
              [appTooltip]="priorityLabel()">
              <svg lucideFlag class="h-5 w-5" [ngClass]="priorityColor()"></svg>
            </span>
          }

          @if (show().assignees) {
            <div class="flex items-center gap-1">
              @for (assignee of task().assignees; track assignee.id) {
                <app-avatar
                  size="sm"
                  class="task-card-user-chip"
                  [name]="assignee.displayName"
                  [imageUrl]="assignee.pictureUrl"
                  [isServiceAccount]="
                    assignee.isServiceAccount ?? false
                  "></app-avatar>
              }
            </div>
          }
        </div>
      </div>
    </div>
  `,
})
export class BoardGroupCardComponent {
  private readonly selection = inject(BoardSelectionService);
  private readonly reviews = inject(TaskReviewRunsService);

  readonly selectionActive = computed(() => this.selection.count() > 0);
  readonly task = input.required<Selected<BoardViewTask>>();

  readonly reviewRunningLabel = aiReviewRunningLabel;

  readonly reviewRunning = computed(() => {
    return this.reviews.isRunning(this.task().id);
  });

  readonly groupId = input.required<number>();
  readonly hiddenFields = input<ReadonlySet<BoardCardField>>(new Set());

  readonly show = computed(() => {
    const hidden = this.hiddenFields();

    return {
      sprint: !hidden.has('sprint'),
      tags: !hidden.has('tags'),
      scopeId: !hidden.has('scopeId'),
      comments: !hidden.has('comments'),
      files: !hidden.has('files'),
      flags: !hidden.has('flags'),
      boards: !hidden.has('boards'),
      estimate: !hidden.has('estimate'),
      priority: !hidden.has('priority'),
      assignees: !hidden.has('assignees'),
      priorityTint: !hidden.has('priorityTint'),
    };
  });

  readonly showSprint = computed(() => {
    return this.show().sprint && !!this.task().sprintName;
  });

  // With both shown the row always renders, so default cards keep today's spacing.
  readonly showChips = computed(() => {
    const show = this.show();
    const hasTags = show.tags && this.task().tags.length > 0;

    return (show.sprint && show.tags) || this.showSprint() || hasTags;
  });
  readonly statusCategory = StatusCategory;
  readonly priority = computed(() => this.task().priority);
  readonly readFlags = hasPermission(PERMISSIONS.flags.read);
  readonly pinned = computed(() => this.task().pinnedScopes.length > 0);

  readonly onMultipleBoards = computed(() => this.task().boardCount > 1);

  readonly boardCountLabel = computed(() => {
    const count = this.task().boardCount;

    return $localize`:Tooltip on the icon marking a task that sits on more than one board:On ${count}:COUNT: boards`;
  });

  readonly pinLabel = computed(() => {
    const scopes = this.task().pinnedScopes;

    if (scopes.length === 1) {
      return pinScopeMarkerLabel(scopes[0]);
    }

    return $localize`:Tooltip on a task pinned at more than one scope:Pinned at several scopes`;
  });

  priorityVisible = computed(() => {
    const p = this.priority();
    return p !== null && p !== undefined && p !== TaskPriority.none;
  });

  priorityColor = computed(() => {
    const p = this.priority() ?? TaskPriority.none;
    return taskPriorityColors[p];
  });

  // The priority tint uses important utilities, so a selected card has to drop
  // them entirely rather than try to layer the selection colour on top.
  cardClasses = computed(() => {
    if (this.task().selected) {
      return 'bg-primary/25! border-primary!';
    }

    const priorityClasses = this.show().priorityTint
      ? taskPriorityCardColors[this.priority() ?? TaskPriority.none]
      : '';

    if (this.pinned()) {
      return `${priorityClasses} border-primary/45!`;
    }

    return priorityClasses;
  });

  // The checkbox sits over the card content, so it carries the same background
  // layers as the card itself to keep the text behind it masked.
  overlayClasses = computed(() => {
    if (this.task().selected) {
      return 'bg-primary/25';
    }

    if (!this.show().priorityTint) return '';

    return taskPriorityCardColors[this.priority() ?? TaskPriority.none];
  });

  onCheckboxClicked(event: MouseEvent) {
    event.stopPropagation();

    if (this.task().selected) {
      this.selection.deselect(this.task().id);
    } else {
      this.selection.select(this.task().id);
    }
  }

  priorityLabel = computed(() => {
    const p = this.priority() ?? TaskPriority.none;
    return taskPriorityLabels[p];
  });

  estimateLabel = computed(() => {
    const { estimateType, estimateValue } = this.task();
    if (estimateValue == null) return null;
    return formatEstimate(
      estimateType ?? EstimateType.storyPoints,
      estimateValue
    );
  });
}
