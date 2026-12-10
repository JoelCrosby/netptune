import { inject, Service, signal } from '@angular/core';
import { SessionService } from '@core/services/session.service';
import { CurrentWorkspaceService } from '@core/services/current-workspace.service';
import { Router } from '@angular/router';
import { AuthService } from '@core/auth/auth.service';
import { clearPendingProviderLink } from '@core/auth/pending-provider-link';
import { clearPendingWorkspaceInvite } from '@core/auth/pending-workspace-invite';
import { routeAfterSignIn } from '@core/auth/route-after-sign-in';
import { clearPendingSourceControlConnect } from '@core/auth/pending-source-control-connect';
import { reloadToLogin } from '@core/auth/reload-to-login';
import { LoginRequest } from '@core/models/login-request';
import { RegisterRequest } from '@core/models/register-request';
import { ConfirmationService } from '@core/services/confirmation.service';
import { AuthCodeRequest, ResetPasswordRequest } from '@core/models/session';
import { getErrorMessage } from '@core/util/error-message';
import { unwrapClientResponse } from '@core/util/rxjs-operators';
import { ConfirmDialogOptions } from '@entry/dialogs/confirm-dialog/confirm-dialog.component';
import { WorkspaceListService } from '@core/services/workspace-list.service';
import { SnackbarService } from '@static/components/snackbar/snackbar.service';
import { catchError, EMPTY, filter, finalize, switchMap } from 'rxjs';

@Service()
export class AuthCommandsService {
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly session = inject(SessionService);
  private readonly currentWorkspace = inject(CurrentWorkspaceService);
  private readonly workspaceList = inject(WorkspaceListService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly snackbar = inject(SnackbarService);

  private readonly loggingIn = signal(false);
  private readonly loginFailed = signal(false);
  private readonly registering = signal(false);
  private readonly confirmingEmail = signal(false);
  private readonly requestingPasswordReset = signal(false);
  private readonly passwordResetSentTo = signal<string | null>(null);
  private readonly resettingPassword = signal(false);

  readonly loginLoading = this.loggingIn.asReadonly();
  readonly loginError = this.loginFailed.asReadonly();
  readonly registerLoading = this.registering.asReadonly();
  readonly confirmEmailLoading = this.confirmingEmail.asReadonly();
  readonly requestPasswordResetLoading =
    this.requestingPasswordReset.asReadonly();
  readonly passwordResetEmail = this.passwordResetSentTo.asReadonly();
  readonly resetPasswordLoading = this.resettingPassword.asReadonly();

  login(request: LoginRequest) {
    this.loggingIn.set(true);
    this.loginFailed.set(false);

    this.authService
      .login(request)
      .pipe(
        catchError(() => {
          this.loginFailed.set(true);

          return EMPTY;
        }),
        finalize(() => this.loggingIn.set(false))
      )
      .subscribe((user) => {
        this.session.establish(user);
        void this.router.navigate(routeAfterSignIn());
      });
  }

  clearLoginError() {
    this.loginFailed.set(false);
  }

  register(request: RegisterRequest) {
    this.registering.set(true);

    this.authService
      .register(request)
      .pipe(
        catchError((error: unknown) => {
          this.snackbar.error(getErrorMessage(error, REGISTER_FAILED));

          return EMPTY;
        }),
        finalize(() => this.registering.set(false))
      )
      .subscribe((user) => {
        if (request.inviteCode) {
          clearPendingWorkspaceInvite();
        }

        this.session.establish(user);
        void this.router.navigate(routeAfterSignIn());
      });
  }

  confirmEmail(request: AuthCodeRequest) {
    this.confirmingEmail.set(true);

    this.authService
      .confirmEmail(request)
      .pipe(
        catchError(() => {
          this.snackbar.open(
            $localize`:Confirmation shown after an action succeeds:Email confirmation code is invalid or expired`
          );
          void this.router.navigate(['/auth/login']);

          return EMPTY;
        }),
        finalize(() => this.confirmingEmail.set(false))
      )
      .subscribe((user) => {
        this.session.establish(user);
        void this.router.navigate(routeAfterSignIn());
        this.snackbar.open(
          $localize`:Confirmation shown after an action succeeds:Email confirmed successfully`
        );
      });
  }

  requestPasswordReset(email: string, turnstile: string) {
    this.requestingPasswordReset.set(true);

    this.authService
      .requestPasswordReset(email, turnstile)
      .pipe(
        unwrapClientResponse(),
        catchError((error: unknown) => {
          this.snackbar.error(getErrorMessage(error, PASSWORD_RESET_FAILED));

          return EMPTY;
        }),
        finalize(() => this.requestingPasswordReset.set(false))
      )
      .subscribe(() => this.passwordResetSentTo.set(email));
  }

  clearPasswordResetSent() {
    this.passwordResetSentTo.set(null);
  }

  resetPassword(request: ResetPasswordRequest) {
    this.resettingPassword.set(true);

    this.authService
      .resetPassword(request)
      .pipe(
        catchError(() => {
          this.snackbar.open(
            $localize`:Confirmation shown after an action succeeds:Reset password request is invalid or expired`
          );
          void this.router.navigate(['/auth/login']);

          return EMPTY;
        }),
        finalize(() => this.resettingPassword.set(false))
      )
      .subscribe((user) => {
        this.session.establish(user);
        void this.router.navigate(routeAfterSignIn());
        this.snackbar.open(
          $localize`:Confirmation shown after an action succeeds:Password has been reset`
        );
      });
  }

  logout(options: { silent?: boolean } = {}) {
    this.confirmation
      .open(LOGOUT_CONFIRMATION, options.silent)
      .pipe(
        filter(Boolean),
        switchMap(() => this.authService.logout()),
        catchError(() => EMPTY)
      )
      .subscribe(() => this.signOut());
  }

  signOut() {
    clearPendingProviderLink();
    clearPendingWorkspaceInvite();
    clearPendingSourceControlConnect();
    this.endSession();
    reloadToLogin();
  }

  /** Drops everything the signed-in user could see, not just the session itself. */
  endSession() {
    this.session.clear();
    this.currentWorkspace.set(undefined);
    this.workspaceList.clear();
  }

  // The signed-in user carries their permissions, so anything that can change them
  // has to fetch the user again.
  refreshCurrentUser() {
    const isAuthenticated = inject(SessionService).isAuthenticated();
    const workspace = inject(CurrentWorkspaceService).workspace();

    if (!isAuthenticated || !workspace) return;

    this.authService
      .currentUser()
      .pipe(catchError(() => EMPTY))
      .subscribe((user) => this.session.setUser(user));
  }
}

const REGISTER_FAILED = $localize`:Error shown when an account could not be created and the server gave no reason:Your account could not be created. Please try again.`;

const PASSWORD_RESET_FAILED = $localize`:Error shown when a password reset email could not be requested:The reset link could not be sent. Please try again.`;

const LOGOUT_CONFIRMATION: ConfirmDialogOptions = {
  acceptLabel: $localize`:Confirms the action in a dialog:Logout`,
  cancelLabel: $localize`:Dismisses a dialog without acting:Cancel`,
  message: $localize`:Body of a confirmation dialog:Are you sure you want to logout?`,
  title: $localize`:Title of a confirmation dialog:Logout`,
};
