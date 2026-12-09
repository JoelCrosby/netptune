import { AriaDescriber } from '@angular/cdk/a11y';
import { DOCUMENT } from '@angular/common';
import { Overlay, OverlayRef } from '@angular/cdk/overlay';
import { ComponentPortal } from '@angular/cdk/portal';
import { ConnectedPosition } from '@angular/cdk/overlay';
import {
  afterRenderEffect,
  Directive,
  ElementRef,
  inject,
  input,
  OnDestroy,
} from '@angular/core';
import { TooltipComponent } from '../components/tooltip/tooltip.component';
import { TooltipHandle, TooltipService } from '../services/tooltip.service';

export type TooltipPosition = 'top' | 'bottom' | 'left' | 'right';

const HOVER_HIDE_DELAY_MS = 100;

const POSITIONS: Record<TooltipPosition, ConnectedPosition> = {
  top: {
    originX: 'center',
    originY: 'top',
    overlayX: 'center',
    overlayY: 'bottom',
    offsetY: -8,
  },
  bottom: {
    originX: 'center',
    originY: 'bottom',
    overlayX: 'center',
    overlayY: 'top',
    offsetY: 8,
  },
  left: {
    originX: 'start',
    originY: 'center',
    overlayX: 'end',
    overlayY: 'center',
    offsetX: -8,
  },
  right: {
    originX: 'end',
    originY: 'center',
    overlayX: 'start',
    overlayY: 'center',
    offsetX: 8,
  },
};

@Directive({
  selector: '[appTooltip]',
  host: {
    '(mouseenter)': 'scheduleShow()',
    '(mouseleave)': 'scheduleHide()',
    '(focusin)': 'showForKeyboardFocus()',
    '(focusout)': 'hide()',
  },
})
export class TooltipDirective implements TooltipHandle, OnDestroy {
  appTooltip = input<string | null | undefined>();
  appTooltipPosition = input<TooltipPosition>('top');
  appTooltipDisabled = input<boolean>(false);

  private el = inject<ElementRef<HTMLElement>>(ElementRef);
  private overlay = inject(Overlay);
  private ariaDescriber = inject(AriaDescriber);
  private document = inject(DOCUMENT);
  private tooltips = inject(TooltipService);

  private overlayRef: OverlayRef | null = null;
  private showTimer: ReturnType<typeof setTimeout> | null = null;
  private hideTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    afterRenderEffect((onCleanup) => {
      const text = this.appTooltip();

      if (!text || this.appTooltipDisabled()) return;

      const element = this.el.nativeElement;

      this.ariaDescriber.describe(element, text, 'tooltip');
      onCleanup(() => {
        this.ariaDescriber.removeDescription(element, text, 'tooltip');
      });
    });
  }

  scheduleShow() {
    this.clearTimers();

    if (this.overlayRef) return;

    const delay = this.tooltips.openDelay();

    if (!delay) {
      this.show();

      return;
    }

    this.showTimer = setTimeout(() => this.show(), delay);
  }

  showForKeyboardFocus() {
    const isKeyboardFocus = this.el.nativeElement.matches(':focus-visible');

    if (isKeyboardFocus) this.show();
  }

  show() {
    this.clearTimers();

    const text = this.appTooltip();
    if (!text || this.appTooltipDisabled() || this.overlayRef) return;

    const position = this.appTooltipPosition();
    const positionStrategy = this.overlay
      .position()
      .flexibleConnectedTo(this.el)
      .withPositions([POSITIONS[position]])
      .withPush(true);

    this.overlayRef = this.overlay.create({
      positionStrategy,
      scrollStrategy: this.overlay.scrollStrategies.reposition(),
    });

    const ref = this.overlayRef.attach(new ComponentPortal(TooltipComponent));
    ref.setInput('text', text);
    ref.setInput('position', position);

    const pane = this.overlayRef.overlayElement;
    pane.addEventListener('mouseenter', () => this.clearTimers());
    pane.addEventListener('mouseleave', () => this.scheduleHide());

    this.document.addEventListener('keydown', this.onDocumentKeydown);
    this.tooltips.opened(this);
  }

  hide() {
    this.clearTimers();

    if (!this.overlayRef) return;

    this.document.removeEventListener('keydown', this.onDocumentKeydown);
    this.overlayRef.dispose();
    this.overlayRef = null;
    this.tooltips.closed(this);
  }

  scheduleHide() {
    this.clearTimers();

    if (!this.overlayRef) return;

    this.hideTimer = setTimeout(() => this.hide(), HOVER_HIDE_DELAY_MS);
  }

  private readonly onDocumentKeydown = (event: KeyboardEvent) => {
    if (event.key === 'Escape') this.hide();
  };

  private clearTimers() {
    if (this.showTimer !== null) clearTimeout(this.showTimer);
    if (this.hideTimer !== null) clearTimeout(this.hideTimer);

    this.showTimer = null;
    this.hideTimer = null;
  }

  ngOnDestroy() {
    this.hide();
  }
}
