import { DOCUMENT } from '@angular/common';
import {
  EnvironmentProviders,
  inject,
  provideAppInitializer,
} from '@angular/core';
import { environment } from '@env/environment';

const beaconUrl = 'https://static.cloudflareinsights.com/beacon.min.js';

export function provideWebAnalytics(): EnvironmentProviders {
  return provideAppInitializer(() => {
    const document = inject(DOCUMENT);
    const token = environment.webAnalyticsToken;

    if (!token) return;

    const script = document.createElement('script');

    script.type = 'module';
    script.src = beaconUrl;
    script.dataset['cfBeacon'] = JSON.stringify({ token });

    document.head.append(script);
  });
}
