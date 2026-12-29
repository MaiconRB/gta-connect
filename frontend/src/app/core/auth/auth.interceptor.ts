import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injector, inject } from '@angular/core';
import { Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { catchError, throwError } from 'rxjs';
import { ToastService } from '../toast/toast.service';
import { AuthService } from './auth.service';

// Interceptor funcional (padrão Angular 15+, substitui a antiga classe HttpInterceptor).
// Registrado uma vez em app.config.ts — todo HttpClient.request() passa por aqui.
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const authService = inject(AuthService);
  const injector = inject(Injector);
  const token = authService.getToken();

  if (!token) {
    return next(request);
  }

  const authorizedRequest = request.clone({
    setHeaders: { Authorization: `Bearer ${token}` },
  });

  return next(authorizedRequest).pipe(
    catchError((error: HttpErrorResponse) => {
      // A sessão morreu no servidor (expirou, senha trocada, conta banida). Várias requisições
      // podem falhar juntas: só a primeira ainda encontra o mesmo token e trata o caso.
      if (error.status === 401 && authService.getToken() === token) {
        const router = injector.get(Router);
        // Buscado só aqui: o carregamento das traduções passa por este interceptor, e pedir o
        // TranslateService antes entraria em ciclo (ver language.interceptor.ts).
        const translate = injector.get(TranslateService);

        authService.logout();
        injector.get(ToastService).info(translate.instant('auth.sessionExpired'));
        router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
      }

      return throwError(() => error);
    }),
  );
};
