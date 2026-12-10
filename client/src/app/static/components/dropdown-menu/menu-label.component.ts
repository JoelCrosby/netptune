import { Component, computed, input } from '@angular/core';
import { cn } from '../button/button.variants';

@Component({
  selector: 'app-menu-label',
  host: { '[class]': 'hostClass()' },
  template: '<ng-content />',
})
export class MenuLabelComponent {
  readonly class = input('');

  protected readonly hostClass = computed(() => {
    return cn(
      'text-muted mx-2 mt-1.5 mb-2 block text-[11px] font-semibold tracking-[0.06em] uppercase',
      this.class()
    );
  });
}
