import { Component } from '@angular/core';
import { BrandBarComponent } from '../brand-bar/brand-bar.component';
import { BuildNumberComponent } from '../build-number/build-number.component';

@Component({
  selector: 'app-brand-shell',
  imports: [BrandBarComponent, BuildNumberComponent],
  host: { class: 'bg-background flex h-dvh flex-col' },
  template: `
    <app-brand-bar>
      <ng-content select="[shellActions]" />
    </app-brand-bar>

    <div class="relative min-h-0 flex-1 overflow-hidden">
      <ng-content select="[shellBackdrop]" />

      <main class="relative h-full overflow-y-auto">
        <div
          class="flex min-h-full items-center justify-center px-4 py-10 md:justify-start md:px-10 lg:pl-55">
          <ng-content />
        </div>
      </main>
    </div>

    <footer
      class="text-foreground/70 border-border flex h-11 shrink-0 items-center border-t px-4 sm:px-6">
      <app-build-number appearance="inline" />
    </footer>
  `,
})
export class BrandShellComponent {}
