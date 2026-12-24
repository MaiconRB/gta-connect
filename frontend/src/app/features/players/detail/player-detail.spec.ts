import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { provideTranslateService } from '@ngx-translate/core';
import { of } from 'rxjs';
import { ConnectionStatus } from '../../../core/social/social.models';
import { SocialService } from '../../../core/social/social.service';
import { PlayerDetail } from './player-detail';

describe('PlayerDetail', () => {
  it('limpa a nota da sessão anterior ao registrar uma sessão nova', () => {
    let status = {
      connectionId: 'c1',
      status: ConnectionStatus.Accepted,
      isRequester: true,
      latestSessionId: 's1',
      myRatingScore: 5 as number | null,
    };
    const social = {
      getConnectionStatus: () => of(status),
      logSession: () => {
        status = { ...status, latestSessionId: 's2', myRatingScore: null };
        return of(undefined);
      },
    };

    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTranslateService({ lang: 'pt-BR' }),
        { provide: SocialService, useValue: social },
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 'p1' }) } } },
      ],
    });

    const component = TestBed.createComponent(PlayerDetail).componentInstance;
    TestBed.inject(HttpTestingController).match(() => true);
    expect(component['ratingScore']()).toBe(5);

    component['logSession']();

    expect(component['ratingScore']()).toBe(0);
  });
});
