/** Tiny history-API router. Cloudflare Pages serves index.html for every path (see public/_redirects). */

export type Route =
  | { name: 'explore'; tab: 'new' | 'following' }
  | { name: 'post'; id: string }
  | { name: 'profile'; username: string }
  | { name: 'login' }
  | { name: 'register' }
  | { name: 'reset' }
  | { name: 'settings' }
  | { name: 'moderation' }
  | { name: 'terms' }
  | { name: 'privacy' }
  | { name: 'download' }
  | { name: 'notfound' };

function parse(path: string): Route {
  const parts = path.replace(/\/+$/, '').split('/').filter(Boolean).map(decodeURIComponent);
  const [first, second] = parts;
  if (!first) return { name: 'explore', tab: 'new' };
  if (first === 'following') return { name: 'explore', tab: 'following' };
  if (first === 'p' && second) return { name: 'post', id: second };
  if (first.startsWith('@')) return { name: 'profile', username: first.slice(1).toLowerCase() };
  const simple = ['login', 'register', 'reset', 'settings', 'moderation', 'terms', 'privacy', 'download'] as const;
  if ((simple as readonly string[]).includes(first) && !second) return { name: first as (typeof simple)[number] };
  return { name: 'notfound' };
}

class Router {
  route = $state<Route>(parse(location.pathname));

  constructor() {
    window.addEventListener('popstate', () => (this.route = parse(location.pathname)));
    // Handle every same-origin <a href> click as client-side navigation.
    document.addEventListener('click', (e) => {
      if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
      const a = (e.target as HTMLElement).closest('a');
      if (!a || a.target || a.hasAttribute('download') || a.origin !== location.origin) return;
      e.preventDefault();
      this.go(a.pathname + a.search);
    });
  }

  go(path: string, replace = false) {
    if (path === location.pathname + location.search) return;
    history[replace ? 'replaceState' : 'pushState']({}, '', path);
    this.route = parse(location.pathname);
    window.scrollTo({ top: 0 });
  }
}

export const router = new Router();
