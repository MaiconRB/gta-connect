import { Routes } from '@angular/router';
import { authGuard, guestGuard, moderatorGuard } from './core/auth/auth.guard';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'jogadores' },
  {
    path: 'login',
    loadComponent: () => import('./features/auth/login/login').then((m) => m.Login),
    canActivate: [guestGuard],
  },
  {
    path: 'registrar',
    loadComponent: () => import('./features/auth/register/register').then((m) => m.Register),
    canActivate: [guestGuard],
  },
  {
    path: 'perfil',
    loadComponent: () => import('./features/profile/profile').then((m) => m.Profile),
    canActivate: [authGuard],
  },
  {
    path: 'jogadores',
    loadComponent: () => import('./features/players/search/player-search').then((m) => m.PlayerSearch),
    canActivate: [authGuard],
  },
  {
    path: 'jogadores/:id',
    loadComponent: () => import('./features/players/detail/player-detail').then((m) => m.PlayerDetail),
    canActivate: [authGuard],
  },
  {
    path: 'mensagens',
    loadComponent: () => import('./features/chat/list/conversation-list').then((m) => m.ConversationList),
    canActivate: [authGuard],
  },
  {
    path: 'mensagens/with/:profileId',
    loadComponent: () => import('./features/chat/thread/conversation-thread').then((m) => m.ConversationThread),
    canActivate: [authGuard],
  },
  {
    path: 'mensagens/:conversationId',
    loadComponent: () => import('./features/chat/thread/conversation-thread').then((m) => m.ConversationThread),
    canActivate: [authGuard],
  },
  {
    path: 'bloqueados',
    loadComponent: () => import('./features/moderation/blocked-list/blocked-list').then((m) => m.BlockedList),
    canActivate: [authGuard],
  },
  {
    path: 'conexoes',
    loadComponent: () => import('./features/social/connections-page/connections-page').then((m) => m.ConnectionsPage),
    canActivate: [authGuard],
  },
  {
    path: 'feed',
    loadComponent: () => import('./features/feed/feed-page/feed-page').then((m) => m.FeedPage),
    canActivate: [authGuard],
  },
  {
    path: 'notificacoes',
    loadComponent: () => import('./features/notifications/notifications-page/notifications-page').then((m) => m.NotificationsPage),
    canActivate: [authGuard],
  },
  {
    path: 'moderacao',
    loadComponent: () =>
      import('./features/moderation-review/reported-profiles-page/reported-profiles-page').then((m) => m.ReportedProfilesPage),
    canActivate: [authGuard, moderatorGuard],
  },
  {
    path: 'moderacao/:profileId',
    loadComponent: () =>
      import('./features/moderation-review/reported-profile-detail-page/reported-profile-detail-page').then(
        (m) => m.ReportedProfileDetailPage,
      ),
    canActivate: [authGuard, moderatorGuard],
  },
  {
    // Rota publica — o usuario pode nao estar logado ao clicar no link de confirmacao.
    path: 'confirmar-email',
    loadComponent: () => import('./features/auth/confirm-email/confirm-email').then((m) => m.ConfirmEmail),
  },
  {
    path: 'esqueci-senha',
    loadComponent: () => import('./features/auth/forgot-password/forgot-password').then((m) => m.ForgotPassword),
  },
  {
    // Sem guestGuard: o link do e-mail precisa abrir mesmo com uma sessão ativa no navegador.
    path: 'redefinir-senha',
    loadComponent: () => import('./features/auth/reset-password/reset-password').then((m) => m.ResetPassword),
  },
  { path: '**', redirectTo: 'login' },
];
