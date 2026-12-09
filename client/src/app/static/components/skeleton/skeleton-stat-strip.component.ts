import { Component, computed, input } from '@angular/core';
import { statStripClass } from '../stat-strip/stat-strip.component';
import { SkeletonComponent } from './skeleton.component';

@Component({
  selector: 'app-skeleton-stat-strip',
  imports: [SkeletonComponent],
  host: { class: 'block' },
  template: `
    <div [class]="stripClass()">
      @for (tile of tileRange(); track $index) {
        <div class="px-6 py-4">
          <app-skeleton class="h-4 w-20" />
          <app-skeleton class="mt-1 h-7 w-12" />
        </div>
      }
    </div>
  `,
})
export class SkeletonStatStripComponent {
  readonly tiles = input(3);

  protected readonly stripClass = computed(() => {
    return statStripClass(this.tiles());
  });

  protected readonly tileRange = computed(() => {
    return Array.from({ length: this.tiles() });
  });
}
