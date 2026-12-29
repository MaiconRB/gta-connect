import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { TranslatePipe, TranslateService } from '@ngx-translate/core';
import { AuthService } from '../../../core/auth/auth.service';
import { extractErrorMessage } from '../../../core/http/problem-details.util';
import { ToastService } from '../../../core/toast/toast.service';
import { InlineErrorComponent } from '../../../shared/inline-error/inline-error';

@Component({
  selector: 'app-delete-account',
  imports: [ReactiveFormsModule, TranslatePipe, InlineErrorComponent],
  templateUrl: './delete-account.html',
})
export class DeleteAccount {
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly translate = inject(TranslateService);

  protected readonly isOpen = signal(false);
  protected readonly isSubmitting = signal(false);
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required]],
  });

  protected close(): void {
    this.form.reset();
    this.errorMessage.set(null);
    this.isOpen.set(false);
  }

  protected onSubmit(): void {
    if (this.form.invalid) {
      return;
    }

    this.isSubmitting.set(true);
    this.errorMessage.set(null);

    this.authService.deleteAccount(this.form.getRawValue().password).subscribe({
      next: () => {
        this.toast.success(this.translate.instant('profile.deleteAccount.done'));
        this.router.navigateByUrl('/login');
      },
      error: (error: HttpErrorResponse) => {
        this.errorMessage.set(extractErrorMessage(error));
        this.isSubmitting.set(false);
      },
    });
  }
}
