import { Component, computed, input } from '@angular/core';
import { SkeletonComponent } from './skeleton.component';

@Component({
  selector: 'app-skeleton-row-list',
  imports: [SkeletonComponent],
  host: { class: 'block' },
  template: `
    @for (row of rowRange(); track $index) {
      <div
        class="border-border box-content flex h-12 items-center gap-3 border-t px-4 first:border-t-0">
        <app-skeleton class="h-4 w-16" />
        <app-skeleton class="h-4 flex-1" />
        <app-skeleton class="h-5 w-20 rounded-full" />
      </div>
    }
  `,
})
export class SkeletonRowListComponent {
  readonly rows = input(3);

  protected readonly rowRange = computed(() => {
    return Array.from({ length: this.rows() });
  });
}
