import {
  assertInInjectionContext,
  linkedSignal,
  ResourceRef,
  Signal,
  WritableSignal,
} from '@angular/core';
import { ClientResponse } from '../models/client-response';
import {
  permissionResource,
  PermissionResourceConfig,
} from './permission.resource';

export interface StableResourceRef<T> {
  /** Writable, so a view can show an edit before the server has agreed to it. */
  readonly value: WritableSignal<T>;
  /** The value as it last arrived, absent while a request is in flight. */
  readonly loadedValue: Signal<T>;
  readonly isLoading: Signal<boolean>;
  readonly error: Signal<unknown>;
  readonly canRead: Signal<boolean>;
  reload(): void;
}

/**
 * A `permissionResource` that holds its previous value for the duration of the next
 * request, rather than blanking and tearing down whatever the view rendered from it.
 */
export function stableResource<T, TRaw = ClientResponse<T>>(
  config: PermissionResourceConfig<T, TRaw>
): StableResourceRef<T | undefined> {
  assertInInjectionContext(stableResource);

  const resource = permissionResource<T, TRaw>(config);

  return {
    value: retainWhileLoading(resource),
    loadedValue: resource.value,
    isLoading: resource.isLoading,
    error: resource.error,
    canRead: resource.canRead,
    reload: () => resource.reload(),
  };
}

/**
 * The retention on its own, for a resource built some other way. A change of `resetOn`
 * drops the held value instead of carrying it into the new request.
 */
export function retainWhileLoading<T>(
  resource: ResourceRef<T>,
  resetOn: () => unknown = () => undefined
): WritableSignal<T> {
  return linkedSignal<RetainSource<T>, T>({
    source: () => ({ key: resetOn(), value: resource.value() }),
    computation: (next, previous) => {
      if (!previous || previous.source.key !== next.key) return next.value;

      return resource.isLoading() ? previous.value : next.value;
    },
  });
}

interface RetainSource<T> {
  key: unknown;
  value: T;
}
