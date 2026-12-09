import {
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { PinnedWorkspacesService } from '@app/features/workspaces/services/pinned-workspaces.service';
import { WorkspaceBadgeComponent } from '@app/shell/workspace-select/workspace-badge.component';
import { ProfileMenuComponent } from '@app/shell/profile-menu.component';
import { Workspace } from '@core/models/workspace';
import { UserPreferencesService } from '@core/services/user-preferences.service';
import { WorkspaceListService } from '@core/services/workspace-list.service';
import { WorkspaceService } from '@core/services/workspace.service';
import { brandingImageUrl } from '@core/util/branding';
import { matchesQuery } from '@core/util/strings';
import { LucidePin, LucideSearchX } from '@lucide/angular';
import { IconButtonComponent } from '@static/components/button/icon-button.component';
import { SupportingTextComponent } from '@static/components/supporting-text.component';
import { AvatarStackComponent } from '@static/components/avatar-stack/avatar-stack.component';
import { BadgeComponent } from '@static/components/badge/badge.component';
import { BrandBarComponent } from '@static/components/brand-bar/brand-bar.component';
import { DatatableCellTemplateDirective } from '@static/components/datatable/datatable-cell-template.directive';
import { DatatableComponent } from '@static/components/datatable/datatable.component';
import { DatatableEmptyDirective } from '@static/components/datatable/datatable-empty.directive';
import {
  DatatableColumn,
  DatatableDataSource,
  DatatableSort,
} from '@static/components/datatable/datatable.types';
import { EmptyStateComponent } from '@static/components/empty-state/empty-state.component';
import { ErrorStateComponent } from '@static/components/error-state/error-state.component';
import { PageBodyComponent } from '@static/components/page-container/page-body.component';
import { PageContainerComponent } from '@static/components/page-container/page-container.component';
import { PageHeaderComponent } from '@static/components/page-header/page-header.component';
import { SearchInputComponent } from '@static/components/search-input/search-input.component';
import {
  SegmentedControlComponent,
  SegmentedOption,
} from '@static/components/segmented-control/segmented-control.component';
import { FromNowPipe } from '@static/pipes/from-now.pipe';

type WorkspaceScope = 'all' | 'pinned';

interface WorkspaceRow {
  workspace: Workspace;
  isPinned: boolean;
  logoUrl: string | null;
}

@Component({
  selector: 'app-workspaces-view',
  imports: [
    AvatarStackComponent,
    BadgeComponent,
    BrandBarComponent,
    DatatableCellTemplateDirective,
    DatatableComponent,
    DatatableEmptyDirective,
    EmptyStateComponent,
    ErrorStateComponent,
    FromNowPipe,
    IconButtonComponent,
    LucidePin,
    LucideSearchX,
    PageBodyComponent,
    PageContainerComponent,
    PageHeaderComponent,
    ProfileMenuComponent,
    RouterLink,
    SearchInputComponent,
    SegmentedControlComponent,
    SupportingTextComponent,
    WorkspaceBadgeComponent,
  ],
  host: { class: 'bg-background flex h-dvh flex-col' },
  template: `
    <app-brand-bar>
      <app-profile-menu [workspaceLinks]="false" />
    </app-brand-bar>

    <main class="min-h-0 flex-1">
      <app-page-container layout="list" [showProgress]="loading()">
        <app-page-header
          toolbar
          i18n-title="Page title for the workspace picker"
          title="Workspaces"
          i18n-filtersLabel="Accessible name of the workspace list filter row"
          filtersLabel="Filter workspaces"
          [actionTitle]="createWorkspaceLabel"
          [count]="count()"
          (actionClick)="onCreateWorkspaceClicked()">
          @if (canFilter()) {
            <app-search-input
              pageHeaderFilters
              [term]="query()"
              (searchChange)="query.set($event ?? '')" />
          }

          @if (canFilter()) {
            <app-segmented-control
              pageHeaderFilters
              variant="subtle"
              i18n-ariaLabel="
                Accessible name of the control that picks which workspaces to
                list
              "
              ariaLabel="Show workspaces"
              [options]="scopeOptions()"
              [(value)]="scope" />
          }
        </app-page-header>

        <app-page-body>
          @if (loadError() && !loaded()) {
            <app-error-state
              i18n-title="Shown when the workspace list fails to load"
              title="Your workspaces could not be loaded"
              i18n-description="Advice shown when a page fails to load"
              description="Check your connection and try again."
              (retry)="onRetry()" />
          } @else {
            <app-datatable
              autoFill
              tableClass="md:min-w-[860px] table-fixed"
              [data]="data"
              [stickyHeader]="true"
              [(sort)]="sort"
              (pointerleave)="heldOrder.set(null)">
              <ng-template appDatatableCell="pinned" let-row>
                <button
                  app-icon-button
                  type="button"
                  size="small"
                  [color]="row.isPinned ? 'primary' : 'muted'"
                  [attr.aria-pressed]="row.isPinned"
                  [attr.aria-label]="pinLabel(row)"
                  [title]="pinLabel(row)"
                  (click)="onPinToggle(row)">
                  <svg
                    lucidePin
                    class="h-4 w-4"
                    [class.fill-current]="row.isPinned"
                    aria-hidden="true"></svg>
                </button>
              </ng-template>

              <ng-template appDatatableCell="name" let-row>
                <div class="flex min-w-0 items-center gap-3 py-1">
                  <app-workspace-badge
                    size="lg"
                    [color]="row.workspace.metaInfo?.color"
                    [letter]="letterOf(row.workspace)"
                    [logoUrl]="row.logoUrl" />

                  <div class="min-w-0">
                    <div class="flex min-w-0 items-center gap-2">
                      <a
                        class="min-w-0 truncate font-medium hover:underline"
                        [routerLink]="['/', row.workspace.slug, 'projects']"
                        (click)="onOpen(row.workspace)">
                        {{ row.workspace.name }}
                      </a>
                      @if (row.workspace.isLastVisited) {
                        <app-badge
                          color="primary"
                          shape="rounded"
                          class="shrink-0"
                          i18n="
                            Label marking the workspace the user last opened
                          ">
                          Last visited
                        </app-badge>
                      }
                    </div>
                    <div class="font-avatar text-muted truncate text-xs">
                      /{{ row.workspace.slug }}
                    </div>
                  </div>
                </div>
              </ng-template>

              <ng-template appDatatableCell="description" let-row>
                @if (row.workspace.description) {
                  <span class="block truncate text-sm">
                    {{ row.workspace.description }}
                  </span>
                } @else {
                  <span class="text-muted text-sm">&mdash;</span>
                }
              </ng-template>

              <ng-template appDatatableCell="members" let-row>
                <div class="flex min-w-0 items-center gap-2">
                  @if (row.workspace.members?.length) {
                    <app-avatar-stack
                      class="shrink-0"
                      [avatars]="row.workspace.members"
                      [limit]="4" />
                  }
                  @let count = row.workspace.memberCount ?? 0;
                  <span class="text-muted text-sm whitespace-nowrap">
                    {{ count }}
                    <ng-container i18n="Number of people in a workspace">
                      {count, plural, =1 {member} other {members}}
                    </ng-container>
                  </span>
                </div>
              </ng-template>

              <ng-template appDatatableCell="updatedAt" let-row>
                <span class="text-muted text-sm whitespace-nowrap">
                  {{ row.workspace.updatedAt | fromNow }}
                </span>
              </ng-template>

              <ng-template appDatatableEmpty>
                <app-empty-state
                  compact
                  [title]="emptyTitle()"
                  [description]="emptyDescription()">
                  <svg emptyStateIcon size="38" lucideSearchX></svg>
                </app-empty-state>
              </ng-template>
            </app-datatable>

            @if (showOrderHint()) {
              <p
                app-supporting-text
                class="mt-3 mb-4"
                i18n="Explains how the workspace list is ordered">
                Pinned workspaces stay at the top. Everything else is ordered by
                recent activity.
              </p>
            }
          }
        </app-page-body>
      </app-page-container>
    </main>
  `,
})
export class WorkspacesViewComponent {
  private readonly router = inject(Router);
  private readonly list = inject(WorkspaceListService);
  private readonly preferences = inject(UserPreferencesService);
  private readonly pinned = inject(PinnedWorkspacesService);
  private readonly workspaceService = inject(WorkspaceService);

  private readonly workspaces = this.list.workspaces;

  readonly loading = this.list.loading;
  readonly loadError = this.list.loadError;

  protected readonly loaded = this.list.loaded;
  protected readonly query = signal('');
  protected readonly scope = signal<WorkspaceScope>('all');
  protected readonly sort = signal<DatatableSort | null>(null);
  protected readonly heldOrder = signal<number[] | null>(null);

  protected readonly createWorkspaceLabel = $localize`:Button that opens the create-workspace page:Create Workspace`;

  private readonly firstLoad = computed(() => {
    return this.loading() && !this.loaded();
  });

  protected readonly count = computed(() => {
    return this.loaded() ? this.workspaces().length : null;
  });

  protected readonly canFilter = computed(() => this.workspaces().length > 1);

  private readonly rows = computed<WorkspaceRow[]>(() => {
    const pinnedIds = this.pinned.pinnedIds();

    return this.workspaces().map((workspace) => ({
      workspace,
      isPinned: pinnedIds.includes(workspace.id),
      logoUrl: brandingImageUrl(workspace.slug, workspace.metaInfo?.logoFileId),
    }));
  });

  protected readonly scopeOptions = computed<SegmentedOption<WorkspaceScope>[]>(
    () => {
      const rows = this.rows();

      return [
        {
          value: 'all',
          label: $localize`:Option that lists every workspace:All`,
          count: rows.length,
        },
        {
          value: 'pinned',
          label: $localize`:Option that lists only pinned workspaces:Pinned`,
          count: rows.filter((row) => row.isPinned).length,
        },
      ];
    }
  );

  private readonly filteredRows = computed(() => {
    const query = this.query();
    const pinnedOnly = this.scope() === 'pinned';

    return this.rows().filter((row) => {
      if (pinnedOnly && !row.isPinned) return false;

      return matchesQuery(row.workspace, query, [
        'name',
        'description',
        'slug',
      ]);
    });
  });

  private readonly orderedRows = computed(() => {
    const rows = this.filteredRows();
    const sort = this.sort();

    if (sort) {
      return sortRows(rows, sort);
    }

    const held = this.heldOrder();

    if (held) {
      return [...rows].sort(
        (left, right) =>
          heldIndex(held, left.workspace.id) -
          heldIndex(held, right.workspace.id)
      );
    }

    return [
      ...rows.filter((row) => row.isPinned),
      ...rows.filter((row) => !row.isPinned),
    ];
  });

  protected readonly showOrderHint = computed(() => {
    return !this.sort() && this.workspaces().length > 1;
  });

  protected readonly emptyTitle = computed(() => {
    const query = this.query().trim();

    if (query) {
      return $localize`:Shown when no workspace matches the filter. QUERY is what the user typed:No workspace matches “${query}:QUERY:”`;
    }

    return $localize`:Shown when the user has not pinned any workspace:No pinned workspaces`;
  });

  protected readonly emptyDescription = computed(() => {
    if (this.query().trim()) {
      return $localize`:Advice shown when no workspace matches the filter:Check the spelling, or create a new workspace.`;
    }

    return $localize`:Advice shown when the user has not pinned any workspace:Pin a workspace to keep it at the top of the list.`;
  });

  private readonly columns: DatatableColumn<WorkspaceRow>[] = [
    {
      id: 'pinned',
      header: '',
      ariaLabel: $localize`:Accessible name of the workspace table column holding the pin buttons:Pinned`,
      visibleOnMobile: true,
      widthClass: 'w-12',
    },
    {
      id: 'name',
      header: $localize`:Workspace table column header:Name`,
      visibleOnMobile: true,
      sortable: true,
      widthClass: 'md:w-[32%]',
    },
    {
      id: 'description',
      header: $localize`:Workspace table column header:Description`,
      visibleOnMobile: false,
    },
    {
      id: 'members',
      header: $localize`:Workspace table column header:Members`,
      visibleOnMobile: false,
      sortable: true,
      widthClass: 'w-48',
    },
    {
      id: 'updatedAt',
      header: $localize`:Workspace table column header for when a workspace last changed:Last activity`,
      visibleOnMobile: false,
      sortable: true,
      widthClass: 'w-36',
    },
  ];

  protected readonly data: DatatableDataSource<WorkspaceRow> = {
    key: 'workspace-list',
    columns: this.columns,
    items: this.orderedRows,
    loading: this.firstLoad,
    trackBy: (_: number, row: WorkspaceRow) => row.workspace.id,
  };

  constructor() {
    // This page renders outside the app shell, which is what normally loads the
    // preferences the pinned ordering reads.
    this.preferences.ensureLoaded();

    effect(() => {
      if (!this.loaded() || this.workspaces().length > 0) {
        return;
      }

      untracked(() => {
        void this.router.navigate(['/workspaces', 'new'], { replaceUrl: true });
      });
    });
  }

  protected letterOf(workspace: Workspace) {
    return workspace.name.trim().charAt(0) || '?';
  }

  protected pinLabel(row: WorkspaceRow) {
    return row.isPinned
      ? $localize`:Button that removes a workspace from the top of the list:Unpin workspace`
      : $localize`:Button that pins a workspace to the top of the list:Pin workspace`;
  }

  protected onPinToggle(row: WorkspaceRow) {
    if (!this.sort()) {
      this.heldOrder.set(this.orderedRows().map((item) => item.workspace.id));
    }

    this.pinned.toggle(row.workspace.id);
  }

  protected onOpen(workspace: Workspace) {
    this.workspaceService.setWorkspace(workspace.slug);
  }

  protected onCreateWorkspaceClicked() {
    void this.router.navigate(['/workspaces', 'new']);
  }

  protected onRetry() {
    this.list.reload();
  }
}

function heldIndex(held: number[], workspaceId: number): number {
  const index = held.indexOf(workspaceId);
  return index === -1 ? held.length : index;
}

function sortRows(rows: WorkspaceRow[], sort: DatatableSort): WorkspaceRow[] {
  const direction = sort.sortDirection === 'asc' ? 1 : -1;

  return [...rows].sort((left, right) => {
    return compareRows(left, right, sort.sortBy) * direction;
  });
}

function compareRows(left: WorkspaceRow, right: WorkspaceRow, sortBy: string) {
  if (sortBy === 'members') {
    return (
      (left.workspace.memberCount ?? 0) - (right.workspace.memberCount ?? 0)
    );
  }

  if (sortBy === 'updatedAt') {
    return timeOf(left.workspace.updatedAt) - timeOf(right.workspace.updatedAt);
  }

  return left.workspace.name.localeCompare(right.workspace.name);
}

function timeOf(date: Date | string | undefined) {
  return date ? new Date(date).getTime() : 0;
}
