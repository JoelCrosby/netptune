import { computed, inject } from '@angular/core';
import { BOARDS_CARD_HIDDEN_FIELDS } from '@core/models/user-preferences';
import { BoardViewService } from '@core/services/board-view.service';
import { UserPreferencesService } from '@core/services/user-preferences.service';

export type BoardCardField =
  | 'sprint'
  | 'tags'
  | 'scopeId'
  | 'comments'
  | 'files'
  | 'flags'
  | 'boards'
  | 'estimate'
  | 'priority'
  | 'assignees'
  | 'priorityTint';

const BOARD_CARD_FIELDS: readonly BoardCardField[] = [
  'sprint',
  'tags',
  'scopeId',
  'comments',
  'files',
  'flags',
  'boards',
  'estimate',
  'priority',
  'assignees',
  'priorityTint',
];

const boardCardFieldLabels: Record<BoardCardField, string> = {
  sprint: $localize`:Board card display option for the sprint badge:Sprint`,
  tags: $localize`:Board card display option for the task tags:Tags`,
  scopeId: $localize`:Board card display option for the task id such as NETP-142:Task ID`,
  comments: $localize`:Board card display option for the icon marking a task with comments:Comments indicator`,
  files: $localize`:Board card display option for the icon marking a task with files:Files indicator`,
  flags: $localize`:Board card display option for the flag count badge:Flags`,
  boards: $localize`:Board card display option for the icon marking a task on several boards:On other boards`,
  estimate: $localize`:Board card display option for the estimate badge:Estimate`,
  priority: $localize`:Board card display option for the priority flag icon:Priority flag`,
  assignees: $localize`:Board card display option for the assignee avatars:Assignees`,
  priorityTint: $localize`:Board card display option for the background colour given by priority:Priority background tint`,
};

const fieldGroups: BoardCardField[][] = [
  ['sprint', 'tags'],
  ['scopeId', 'comments', 'files', 'flags', 'boards'],
  ['estimate', 'priority', 'assignees'],
  ['priorityTint'],
];

export const boardCardFieldGroups = fieldGroups.map((fields) => {
  return fields.map((value) => ({ value, label: boardCardFieldLabels[value] }));
});

const isBoardCardField = (value: string): value is BoardCardField =>
  (BOARD_CARD_FIELDS as readonly string[]).includes(value);

function decodeBoardCardHiddenFields(value: unknown): BoardCardField[] {
  if (typeof value !== 'string') return [];

  const fields = value.split(',').filter(isBoardCardField);

  return BOARD_CARD_FIELDS.filter((field) => fields.includes(field));
}

function boardCardHiddenFieldsForBoard(
  value: unknown,
  boardId: number
): BoardCardField[] {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return [];

  const encoded = (value as Record<string, unknown>)[boardId];

  return decodeBoardCardHiddenFields(encoded);
}

export function withBoardCardHiddenFields(
  value: unknown,
  boardId: number,
  hidden: BoardCardField[]
): Record<string, string> {
  const next: Record<string, string> = {};

  if (value && typeof value === 'object' && !Array.isArray(value)) {
    for (const [id, encoded] of Object.entries(value)) {
      const fields = decodeBoardCardHiddenFields(encoded);
      const isOtherBoard = id !== String(boardId);

      if (isOtherBoard && fields.length) next[id] = fields.join(',');
    }
  }

  const fields = BOARD_CARD_FIELDS.filter((field) => hidden.includes(field));

  if (fields.length) next[boardId] = fields.join(',');

  return next;
}

export function boardCardHiddenFields() {
  const preferences = inject(UserPreferencesService);
  const board = inject(BoardViewService).board;

  return computed<ReadonlySet<BoardCardField>>(() => {
    const boardId = board()?.id;

    if (boardId === undefined) return new Set();

    const value = preferences.effectiveValueFor(BOARDS_CARD_HIDDEN_FIELDS);

    return new Set(boardCardHiddenFieldsForBoard(value, boardId));
  });
}
