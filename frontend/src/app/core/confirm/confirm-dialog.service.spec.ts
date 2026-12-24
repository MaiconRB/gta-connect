import { TestBed } from '@angular/core/testing';
import { provideTranslateService } from '@ngx-translate/core';
import { ConfirmDialogService } from './confirm-dialog.service';

describe('ConfirmDialogService', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideTranslateService({ lang: 'pt-BR' })] });
  });

  async function openAndClick(buttonIndex: number): Promise<boolean> {
    const result = TestBed.inject(ConfirmDialogService).confirm({ title: 'Bloquear?', message: 'Tem certeza?' });
    TestBed.tick();

    const dialog = document.querySelector('[role="alertdialog"]')!;
    expect(dialog.textContent).toContain('Bloquear?');
    dialog.querySelectorAll('button')[buttonIndex].click();

    return result;
  }

  it('abre o diálogo e resolve true ao confirmar', async () => {
    expect(await openAndClick(1)).toBe(true);
  });

  it('resolve false ao cancelar', async () => {
    expect(await openAndClick(0)).toBe(false);
  });
});
