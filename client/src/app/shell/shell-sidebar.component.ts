import { Component, computed, inject, output } from '@angular/core';
import { SessionService } from '@core/services/session.service';
import { hasPermission } from '@core/auth/has-permission';
import { Workspace } from '@core/models/workspace';
import { currentSprintsResource } from '@core/resources/sprint.resource';
import { PinnedQueriesService } from '@app/features/queries/services/pinned-queries.service';
import { savedQueriesResource } from '@app/features/queries/resources/saved-query.resource';
import { pinnedTasksResource } from '@core/resources/task-pin.resource';
import { TaskPin, TaskPinScope } from '@core/models/task-pin';
import { pinScopeGroupName, pinScopeIcons } from '@core/util/pin-scope';
import {
  LucideArchive,
  LucideBell,
  LucideCalendarDays,
  LucideCalendarRange,
  LucideChartNoAxesColumn,
  LucideChartGantt,
  LucideChartSpline,
  LucideFileText,
  LucideCog,
  LucideGitFork,
  LucideLayoutDashboard,
  LucideLayoutGrid,
  LucideListChecks,
  LucideListFilter,
  LucidePin,
  LucideLogs,
  LucideHardDrive,
  LucideSettings,
  LucideSettings2,
  LucideShield,
  LucideSlidersHorizontal,
  LucideSparkles,
  LucideBot,
  LucideDatabase,
  LucideGitBranch,
  LucideSquareCheckBig,
  LucideTable2,
  LucideTag,
  LucideUsers,
  LucideWorkflow,
} from '@lucide/angular';
import { AvatarComponent } from '@static/components/avatar/avatar.component';
import { ScrollOverflowDirective } from '@static/directives/scroll-overflow.directive';
import { PERMISSIONS } from '../core/auth/permissions';
import { ShellMenuLinkListComponent } from './shell-menu-link-list.component';
import {
  ShellMenuLink,
  ShellMenuLinkComponent,
} from './shell-menu-link.component';
import { ShellSidebarCollapseComponent } from './shell-sidebar-collapse.component';
import { ShellService } from './shell.service';
import { WorkspaceSelectComponent } from './workspace-select/workspace-select.component';

/** Active sprints listed under the Sprints menu. Overview links to the full list. */
const maxSprintLinks = 2;

@Component({
  selector: 'app-shell-sidebar',
  template: `
    <div
      class="border-side-bar-border bg-side-bar z-10 flex h-full flex-col overflow-hidden border-r [transition:width_.2s_ease-in-out]">
      <app-workspace-select
        idKey="id"
        labelKey="name"
        (selectChange)="onWorkspaceChange($event)"
        class="border-b border-transparent transition-colors"
        [class.border-side-bar-border!]="linksScroll.overflowing()" />

      <div
        class="custom-scroll flex min-h-0 flex-1 flex-col overflow-x-hidden overflow-y-auto"
        appScrollOverflow
        #linksScroll="appScrollOverflow">
        @for (group of linkGroups(); track $index) {
          @if (!$first) {
            <div class="border-side-bar-border border-t"></div>
          }

          <app-shell-menu-link-list>
            @for (link of group; track link.value) {
              <app-shell-menu-link [link]="link" />
            }
          </app-shell-menu-link-list>
        }

        <div class="flex-1"></div>

        <app-shell-menu-link-list>
          @for (link of bottomLinks(); track link.value) {
            <app-shell-menu-link [link]="link" />
          }

          @if (user(); as user) {
            <app-shell-menu-link [link]="profileLink">
              <app-avatar
                class="app-menu-link-profile -ml-1"
                [name]="user.displayName"
                [imageUrl]="user.pictureUrl"
                size="sm"
                [border]="true"
                [tooltip]="false" />
            </app-shell-menu-link>
          }
        </app-shell-menu-link-list>
      </div>

      <app-shell-sidebar-collapse />
    </div>
  `,
  imports: [
    WorkspaceSelectComponent,
    AvatarComponent,
    ShellMenuLinkComponent,
    ShellMenuLinkListComponent,
    ShellSidebarCollapseComponent,
    ScrollOverflowDirective,
  ],
})
export class ShellSidebarComponent {
  shell = inject(ShellService);

  readonly profileLink: ShellMenuLink = {
    label: $localize`:Sidebar link to the signed-in user's profile:Profile`,
    value: ['./profile'],
  };

  private readonly currentSprintsRef = currentSprintsResource();
  private readonly savedQueriesRef = savedQueriesResource();
  private readonly pinnedTasksRef = pinnedTasksResource();
  private readonly pinnedQueries = inject(PinnedQueriesService);

  currentSprints = this.currentSprintsRef.value;

  authenticated = inject(SessionService).isAuthenticated;

  isAssistantAvailable = inject(SessionService).isAssistantAvailable;

  canReadMembers = hasPermission(PERMISSIONS.members.read);
  canReadWorkspace = hasPermission(PERMISSIONS.workspace.read);
  canReadTags = hasPermission(PERMISSIONS.tags.read);
  canReadStatuses = hasPermission(PERMISSIONS.statuses.read);
  canReadRelationTypes = hasPermission(PERMISSIONS.relationTypes.read);

  canReadServiceAccounts = hasPermission(PERMISSIONS.serviceAccounts.read);
  canExportData = hasPermission(PERMISSIONS.tasks.export);
  canReadAudit = hasPermission(PERMISSIONS.audit.read);
  canReadStorage = hasPermission(PERMISSIONS.storage.read);
  canReadSprints = hasPermission(PERMISSIONS.sprints.read);
  canReadAutomations = hasPermission(PERMISSIONS.automations.read);
  canReadCalendar = hasPermission(PERMISSIONS.calendar.read);
  canReadReports = hasPermission(PERMISSIONS.reports.read);
  canReadQueries = hasPermission(PERMISSIONS.queries.read);
  canReadPages = hasPermission(PERMISSIONS.pages.read);
  canReadTasks = hasPermission(PERMISSIONS.tasks.read);
  canRestoreTasks = hasPermission(PERMISSIONS.tasks.restore);
  canReadAssistantConversations = hasPermission(
    PERMISSIONS.assistant.readAllConversations
  );
  canReadSourceControl = hasPermission(PERMISSIONS.sourceControl.read);

  linkGroups = computed(() => {
    const groups = [this.workLinks(), this.viewLinks(), this.teamLinks()];

    return groups.filter((group) => group.length > 0);
  });

  private workLinks = computed(() => {
    const links: ShellMenuLink[] = [];

    const canSeeDashboard = this.authenticated() || this.canReadTasks();

    if (canSeeDashboard) {
      links.push({
        label: $localize`:Sidebar link to the workspace dashboard:Dashboard`,
        value: ['./dashboard'],
        icon: LucideLayoutDashboard,
      });
    }

    links.push(
      {
        label: $localize`:Sidebar link to the task list:Tasks`,
        value: ['./tasks'],
        icon: LucideSquareCheckBig,
        children: this.canRestoreTasks()
          ? [
              {
                label: $localize`:Sidebar link to the archived task list:Archive`,
                value: ['./tasks/archive'],
                icon: LucideArchive,
              },
            ]
          : undefined,
      },
      {
        label: $localize`:Sidebar link to the kanban board list:Boards`,
        value: ['./boards'],
        icon: LucideTable2,
      }
    );

    if (this.canReadSprints()) {
      const activeSprints = this.currentSprints()
        .slice(0, maxSprintLinks)
        .map((sprint) => ({
          label: sprint.name,
          value: ['./sprints', sprint.identifier],
          icon: LucideCalendarRange,
        }));

      links.push({
        label: $localize`:Sidebar link to the sprint list:Sprints`,
        value: ['./sprints'],
        icon: LucideCalendarRange,
        children: [
          {
            label: $localize`:Sidebar link to the sprint backlog:Backlog`,
            value: ['./sprints/backlog'],
            icon: LucideLogs,
          },
          ...activeSprints,
        ],
      });
    }

    links.push({
      label: $localize`:Sidebar link to the project list:Projects`,
      value: ['./projects'],
      icon: LucideChartNoAxesColumn,
    });

    return links;
  });

  private viewLinks = computed(() => {
    const links: ShellMenuLink[] = [];

    if (this.canReadPages()) {
      links.push({
        label: $localize`:Sidebar link to the workspace pages:Pages`,
        value: ['./pages'],
        icon: LucideFileText,
      });
    }

    links.push({
      label: $localize`:Sidebar link to the roadmap timeline:Roadmap`,
      value: ['./roadmap'],
      icon: LucideChartGantt,
    });

    if (this.canReadCalendar()) {
      links.push({
        label: $localize`:Sidebar link to the calendar:Calendar`,
        value: ['./calendar'],
        icon: LucideCalendarDays,
      });
    }

    if (this.canReadReports()) {
      links.push({
        label: $localize`:Sidebar link to the reporting views:Reports`,
        value: ['./reports'],
        icon: LucideChartSpline,
      });
    }

    if (this.canReadQueries()) {
      links.push({
        label: $localize`:Sidebar link to the saved query list:Queries`,
        value: ['./queries'],
        icon: LucideListFilter,
        children: this.pinnedQueryLinks(),
      });
    }

    const pinnedTaskCount = this.pinnedTasksRef.value().length;

    if (pinnedTaskCount) {
      links.push({
        label: $localize`:Sidebar link to the pinned task list:Pinned`,
        value: ['./pinned'],
        icon: LucidePin,
        count: pinnedTaskCount,
        children: this.pinnedScopeLinks(),
      });
    }

    return links;
  });

  private teamLinks = computed(() => {
    const links: ShellMenuLink[] = [];

    if (this.canReadMembers()) {
      links.push({
        label: $localize`:Sidebar link to the workspace member list:Users`,
        value: ['./users'],
        icon: LucideUsers,
      });
    }

    if (this.canReadAutomations()) {
      links.push({
        label: $localize`:Sidebar link to the workspace automation rules:Automations`,
        value: ['./automations'],
        icon: LucideWorkflow,
      });
    }

    return links;
  });

  private readonly pins = computed<TaskPin[]>(() => {
    return this.pinnedTasksRef.value().flatMap((pinned) => pinned.pins);
  });

  private pinnedScopeLinks(): ShellMenuLink[] | undefined {
    const groups = new Map<string, PinScopeGroup>();

    for (const pin of this.pins()) {
      const key = `${pin.scope}:${pin.scopeEntityId}`;
      const existing = groups.get(key);

      if (existing) {
        existing.count += 1;
        continue;
      }

      groups.set(key, {
        scope: pin.scope,
        label: pinScopeGroupName(pin.scope, pin.scopeName),
        count: 1,
      });
    }

    const links = [...groups.values()].sort(byPinScope).map((group) => ({
      label: group.label,
      value: ['./pinned'],
      icon: pinScopeIcons[group.scope],
      count: group.count,
    }));

    return links.length ? links : undefined;
  }

  // A query somebody unshared or deleted disappears from the sidebar on the next load rather than
  // leaving a link that 404s, because the pinned ids are matched against what the list actually returns.
  private pinnedQueryLinks(): ShellMenuLink[] | undefined {
    const pinnedIds = this.pinnedQueries.pinnedIds();

    if (!pinnedIds.length) return undefined;

    const links = this.savedQueriesRef
      .value()
      .filter((savedQuery) => pinnedIds.includes(savedQuery.id))
      .map((savedQuery) => ({
        label: savedQuery.name,
        value: ['./queries', savedQuery.slug],
        icon: LucideListFilter,
      }));

    return links.length ? links : undefined;
  }

  private workspaceSettingsLinks = computed(() => {
    if (!this.authenticated()) return [];

    const links: ShellMenuLink[] = [];

    if (this.canReadWorkspace()) {
      links.push({
        label: $localize`:Sidebar link to general workspace settings:General`,
        value: ['./settings/workspace/general'],
        icon: LucideLayoutGrid,
      });
    }

    if (this.canReadTags()) {
      links.push({
        label: $localize`:Sidebar link to workspace tag settings:Tags`,
        value: ['./settings/workspace/tags'],
        icon: LucideTag,
      });
    }

    if (this.canReadStatuses()) {
      links.push({
        label: $localize`:Sidebar link to workspace task status settings:Statuses`,
        value: ['./settings/workspace/statuses'],
        icon: LucideListChecks,
      });
    }

    if (this.canReadRelationTypes()) {
      links.push({
        label: $localize`:Sidebar link to workspace task relation type settings:Relations`,
        value: ['./settings/workspace/relations'],
        icon: LucideGitFork,
      });
    }

    if (this.canReadServiceAccounts()) {
      links.push({
        label: $localize`:Sidebar link to workspace service account settings:Service Accounts`,
        value: ['./settings/workspace/service-accounts'],
        icon: LucideBot,
      });
    }

    if (this.canReadAssistantConversations()) {
      links.push({
        label: $localize`:Sidebar link to the workspace assistant settings:Assistant`,
        value: ['./settings/workspace/assistant'],
        icon: LucideSparkles,
      });
    }

    if (this.canReadSourceControl()) {
      links.push({
        label: $localize`:Sidebar link to the workspace source control settings:Source Control`,
        value: ['./settings/workspace/source-control'],
        icon: LucideGitBranch,
      });
    }

    if (this.canExportData()) {
      links.push({
        label: $localize`:Sidebar link to workspace import and export settings:Data`,
        value: ['./settings/workspace/data'],
        icon: LucideDatabase,
      });
    }

    if (this.canReadStorage()) {
      links.push({
        label: $localize`:Sidebar link to uploaded file storage:Storage`,
        value: ['./storage'],
        icon: LucideHardDrive,
      });
    }

    if (this.canReadAudit()) {
      links.push({
        label: $localize`:Sidebar link to the workspace audit log:Audit Log`,
        value: ['./audit'],
        icon: LucideShield,
      });
    }

    return links;
  });

  private personalSettingsLinks = computed(() => {
    if (!this.authenticated()) return [];

    const links: ShellMenuLink[] = [
      {
        label: $localize`:Sidebar link to general personal settings:General`,
        value: ['./settings/personal/general'],
        icon: LucideSlidersHorizontal,
      },
      {
        label: $localize`:Sidebar link to the notification list:Notifications`,
        value: ['./notifications'],
        icon: LucideBell,
      },
      {
        label: $localize`:Sidebar link to personal notification preference settings:Notification Preferences`,
        value: ['./settings/personal/notifications'],
        icon: LucideCog,
      },
    ];

    if (this.isAssistantAvailable()) {
      links.push({
        label: $localize`:Sidebar link to the personal assistant key settings:Assistant`,
        value: ['./settings/personal/assistant'],
        icon: LucideSparkles,
      });
    }

    return links;
  });

  bottomLinks = computed(() => {
    const links: ShellMenuLink[] = [];

    const [defaultWorkspaceSettingsLink, ...workspaceSettingsChildren] =
      this.workspaceSettingsLinks();

    if (defaultWorkspaceSettingsLink) {
      links.push({
        label: $localize`:Sidebar link to workspace settings:Workspace`,
        value: defaultWorkspaceSettingsLink.value,
        icon: LucideSettings2,
        overviewLabel: defaultWorkspaceSettingsLink.label,
        overviewIcon: defaultWorkspaceSettingsLink.icon,
        children: workspaceSettingsChildren,
      });
    }

    const [defaultPersonalSettingsLink, ...personalSettingsChildren] =
      this.personalSettingsLinks();

    if (defaultPersonalSettingsLink) {
      links.push({
        label: $localize`:Sidebar link to personal settings:Settings`,
        value: defaultPersonalSettingsLink.value,
        icon: LucideSettings,
        overviewLabel: defaultPersonalSettingsLink.label,
        overviewIcon: defaultPersonalSettingsLink.icon,
        children: personalSettingsChildren,
      });
    }

    return links;
  });

  user = inject(SessionService).currentUser;
  workspaceChange = output<Workspace>();

  onWorkspaceChange(workspace: Workspace) {
    this.workspaceChange.emit(workspace);
  }
}

interface PinScopeGroup {
  scope: TaskPinScope;
  label: string;
  count: number;
}

const pinScopeWeight: Record<TaskPinScope, number> = {
  [TaskPinScope.user]: 0,
  [TaskPinScope.board]: 1,
  [TaskPinScope.project]: 2,
  [TaskPinScope.workspace]: 3,
};

function byPinScope(left: PinScopeGroup, right: PinScopeGroup): number {
  const weight = pinScopeWeight[left.scope] - pinScopeWeight[right.scope];

  if (weight !== 0) return weight;

  return left.label.localeCompare(right.label);
}
