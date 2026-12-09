import { Service } from '@angular/core';

const OPEN_DELAY_MS = 250;
const WARM_WINDOW_MS = 400;

export interface TooltipHandle {
  hide(): void;
}

@Service()
export class TooltipService {
  private active: TooltipHandle | null = null;
  private lastClosedAt = 0;

  openDelay() {
    const recentlyClosed =
      performance.now() - this.lastClosedAt < WARM_WINDOW_MS;

    return this.active || recentlyClosed ? 0 : OPEN_DELAY_MS;
  }

  opened(handle: TooltipHandle) {
    const previous = this.active;

    this.active = handle;

    if (previous && previous !== handle) {
      previous.hide();
    }
  }

  closed(handle: TooltipHandle) {
    if (this.active !== handle) return;

    this.active = null;
    this.lastClosedAt = performance.now();
  }
}
