/** Toasts and theme, shared across the site. */

type Toast = { id: number; text: string; kind: 'info' | 'error' };

class Ui {
  toasts = $state<Toast[]>([]);
  dark = $state(true);
  #next = 0;

  constructor() {
    try {
      this.dark = localStorage.getItem('piqsel-theme') !== 'light';
    } catch {
      /* storage blocked: stay dark */
    }
    this.applyTheme();
  }

  toast(text: string, kind: Toast['kind'] = 'info') {
    const id = ++this.#next;
    this.toasts.push({ id, text, kind });
    setTimeout(() => (this.toasts = this.toasts.filter((t) => t.id !== id)), 4200);
  }

  toggleTheme() {
    this.dark = !this.dark;
    try {
      localStorage.setItem('piqsel-theme', this.dark ? 'dark' : 'light');
    } catch {
      /* not remembered, still applied */
    }
    this.applyTheme();
  }

  applyTheme() {
    document.documentElement.dataset.theme = this.dark ? 'dark' : 'light';
  }
}

export const ui = new Ui();
