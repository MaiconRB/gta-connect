// Node 25+ expõe um `localStorage` global próprio, que fica undefined sem a flag
// --localstorage-file. Como a chave já existe, o Vitest não a substitui pela do jsdom —
// aqui apontamos para a implementação do jsdom, que é a que imita o navegador.
const { jsdom } = globalThis as unknown as { jsdom?: { window: Window } };

if (jsdom && !globalThis.localStorage) {
  Object.defineProperty(globalThis, 'localStorage', {
    value: jsdom.window.localStorage,
    configurable: true,
  });
}
