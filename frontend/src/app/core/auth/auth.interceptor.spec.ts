import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { provideTranslateService } from '@ngx-translate/core';
import { ToastService } from '../toast/toast.service';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;

  beforeEach(() => {
    localStorage.setItem(
      'gtaconnect.auth',
      JSON.stringify({ token: 'abc', expiresAtUtc: new Date(Date.now() + 60_000).toISOString() }),
    );
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        provideTranslateService(),
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => localStorage.clear());

  it('encerra a sessão uma vez só quando várias requisições recebem 401', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    http.get('/api/a').subscribe({ error: () => undefined });
    http.get('/api/b').subscribe({ error: () => undefined });

    backend.expectOne('/api/a').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/b').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(false);
    expect(TestBed.inject(ToastService).toasts().length).toBe(1);
    expect(navigate).toHaveBeenCalledExactlyOnceWith(['/login'], { queryParams: { returnUrl: '/' } });
  });

  it('mantém a sessão em outros erros', () => {
    http.get('/api/a').subscribe({ error: () => undefined });

    backend.expectOne('/api/a').flush(null, { status: 500, statusText: 'Erro' });

    expect(TestBed.inject(AuthService).isAuthenticated()).toBe(true);
  });
});
