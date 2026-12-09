import { Component } from '@angular/core';
import { BrandLogoComponent } from '../brand-logo.component';

@Component({
  selector: 'app-brand-bar',
  imports: [BrandLogoComponent],
  host: {
    role: 'banner',
    class:
      'border-border flex h-15 shrink-0 items-center justify-between gap-4 border-b px-4 sm:px-6',
  },
  template: `
    <div class="flex items-center gap-3">
      <app-brand-logo size="small" />
      <span class="text-base font-semibold">{{ brandName }}</span>
    </div>

    <ng-content />
  `,
})
export class BrandBarComponent {
  protected readonly brandName = 'Netptune';
}
