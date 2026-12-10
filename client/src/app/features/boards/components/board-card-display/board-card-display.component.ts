import {
  Component,
  ElementRef,
  computed,
  inject,
  linkedSignal,
} from '@angular/core';
import { BOARDS_CARD_HIDDEN_FIELDS } from '@core/models/user-preferences';
import { BoardViewService } from '@core/services/board-view.service';
import { UserPreferencesService } from '@core/services/user-preferences.service';
import { LucideSlidersHorizontal } from '@lucide/angular';
import { finalize } from 'rxjs';
import { DropdownMenuComponent } from '@static/components/dropdown-menu/dropdown-menu.component';
import { MenuCheckboxItemComponent } from '@static/components/dropdown-menu/menu-checkbox-item.component';
import { MenuItemComponent } from '@static/components/dropdown-menu/menu-item.component';
import { MenuLabelComponent } from '@static/components/dropdown-menu/menu-label.component';
import { MenuSeparatorComponent } from '@static/components/dropdown-menu/menu-separator.component';
import { FilterActionButtonComponent } from '@static/components/filter-action-button/filter-action-button.component';
import {
  BoardCardField,
  boardCardFieldGroups,
  boardCardHiddenFields,
  withBoardCardHiddenFields,
} from '@boards/util/board-card-display';

@Component({
  selector: 'app-board-card-display',
  imports: [
    FilterActionButtonComponent,
    DropdownMenuComponent,
    MenuCheckboxItemComponent,
    MenuItemComponent,
    MenuLabelComponent,
    MenuSeparatorComponent,
  ],
  template: `
    <app-filter-action-button
      i18n-label="Button that opens the board card display options"
      label="Card display"
      i18n-shortLabel="Short text on the board card display button"
      shortLabel="Display"
      [icon]="icon"
      [color]="hiddenCount() ? 'primary' : undefined"
      [value]="hiddenLabel()"
      [dot]="hiddenCount() > 0"
      [expanded]="menu.showing()"
      (action)="menu.toggle(el.nativeElement)" />

    <app-dropdown-menu #menu>
      <div class="min-w-56">
        <app-menu-label i18n="Heading of the board card display menu">
          Show on cards
        </app-menu-label>

        @for (group of groups; track group; let first = $first) {
          @if (!first) {
            <app-menu-separator />
          }

          @for (field of group; track field.value) {
            <button
              app-menu-checkbox-item
              [checked]="!hidden().has(field.value)"
              (checkedChange)="onToggle(field.value, $event)">
              {{ field.label }}
            </button>
          }
        }

        <app-menu-separator />

        <button
          app-menu-item
          [disabled]="hiddenCount() === 0"
          i18n="Button that shows every part of the board cards again"
          (click)="persist([])">
          Reset to default
        </button>
      </div>
    </app-dropdown-menu>
  `,
})
export class BoardCardDisplayComponent {
  readonly el = inject(ElementRef);
  private readonly preferences = inject(UserPreferencesService);
  private readonly board = inject(BoardViewService).board;
  private readonly saved = boardCardHiddenFields();

  readonly icon = LucideSlidersHorizontal;
  readonly groups = boardCardFieldGroups;

  private pendingSaves = 0;

  // Clicks made while a save is in flight build on this local copy, not on the
  // saved value, which is stale until every save has returned.
  readonly hidden = linkedSignal<
    ReadonlySet<BoardCardField>,
    ReadonlySet<BoardCardField>
  >({
    source: this.saved,
    computation: (saved, previous) => {
      if (this.pendingSaves > 0 && previous) return previous.value;

      return saved;
    },
  });

  readonly hiddenCount = computed(() => this.hidden().size);

  readonly hiddenLabel = computed(() => {
    const count = this.hiddenCount();

    if (!count) return null;

    return $localize`:Board card display button value. COUNT is how many card parts are hidden:${count}:COUNT: hidden`;
  });

  onToggle(field: BoardCardField, visible: boolean) {
    const next = new Set(this.hidden());

    if (visible) {
      next.delete(field);
    } else {
      next.add(field);
    }

    this.persist([...next]);
  }

  persist(hidden: BoardCardField[]) {
    const boardId = this.board()?.id;

    if (boardId === undefined) return;

    this.hidden.set(new Set(hidden));
    this.pendingSaves++;

    const value = this.preferences.effectiveValueFor(BOARDS_CARD_HIDDEN_FIELDS);

    this.preferences
      .updateValue(
        BOARDS_CARD_HIDDEN_FIELDS,
        'workspace',
        withBoardCardHiddenFields(value, boardId, hidden)
      )
      .pipe(
        finalize(() => {
          this.pendingSaves--;

          if (this.pendingSaves === 0) this.hidden.set(this.saved());
        })
      )
      .subscribe();
  }
}
