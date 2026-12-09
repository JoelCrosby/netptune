import { Component, computed, input } from '@angular/core';
import { cn } from '../button/button.variants';
import { SignalTone, signalToneText } from '../tones';

export interface StatStripItem {
  label: string;
  value: string | number;
  suffix?: string;
  valueClass?: string;
  note?: string;
  noteTone?: SignalTone;
}

const columnClasses: Record<number, string> = {
  1: 'sm:grid-cols-1',
  2: 'sm:grid-cols-2 sm:divide-x sm:divide-y-0',
  3: 'sm:grid-cols-3 sm:divide-x sm:divide-y-0',
  4: 'sm:grid-cols-4 sm:divide-x sm:divide-y-0',
  5: 'sm:grid-cols-5 sm:divide-x sm:divide-y-0',
};

export function statStripClass(columnCount: number): string {
  const columns = columnClasses[columnCount] ?? columnClasses[3];

  return cn(
    'border-border divide-border grid grid-cols-1 divide-y border-t',
    columns
  );
}

@Component({
  selector: 'app-stat-strip',
  host: { class: 'block' },
  template: `
    <dl [class]="stripClass()">
      @for (item of items(); track item.label) {
        <div class="px-6 py-4">
          <dt class="text-muted text-xs font-medium tracking-wide uppercase">
            {{ item.label }}
          </dt>
          <dd [class]="valueClass(item)">
            {{ item.value }}
            @if (item.suffix) {
              <span class="text-muted text-sm font-normal">
                {{ item.suffix }}
              </span>
            }
          </dd>
          @if (item.note) {
            <dd class="mt-0.5 text-xs" [class]="noteClass(item)">
              {{ item.note }}
            </dd>
          }
        </div>
      }
    </dl>
  `,
})
export class StatStripComponent {
  readonly items = input.required<readonly StatStripItem[]>();

  protected readonly stripClass = computed(() => {
    return statStripClass(this.items().length);
  });

  protected noteClass(item: StatStripItem): string {
    return signalToneText[item.noteTone ?? 'muted'];
  }

  protected valueClass(item: StatStripItem): string {
    return cn('mt-1 text-lg font-semibold tabular-nums', item.valueClass ?? '');
  }
}
