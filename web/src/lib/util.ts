/** Discord-style rarity of a username by length: shorter names are rarer. */
export function rarity(username: string): { label: string; tier: number } | null {
  const n = username.length;
  if (n === 1) return { label: 'Legendary', tier: 4 };
  if (n === 2) return { label: 'Epic', tier: 3 };
  if (n === 3) return { label: 'Rare', tier: 2 };
  if (n === 4) return { label: 'Uncommon', tier: 1 };
  return null;
}

export const USERNAME_PATTERN = /^[a-z0-9_.]{1,20}$/;

export function usernameProblem(name: string): string | null {
  if (!name) return 'Pick a username.';
  if (name.length > 20) return 'At most 20 characters.';
  if (!USERNAME_PATTERN.test(name)) return 'Only lowercase letters, numbers, _ and . are allowed.';
  if (name.startsWith('.') || name.endsWith('.') || name.includes('..')) return "Dots can't be at the start, end, or doubled.";
  return null;
}

export function timeAgo(iso: string): string {
  const s = Math.max(1, (Date.now() - new Date(iso).getTime()) / 1000);
  if (s < 60) return 'just now';
  const units: [number, string][] = [[60, 'm'], [3600, 'h'], [86400, 'd'], [604800, 'w']];
  for (let i = units.length - 1; i >= 0; i--) {
    if (s >= units[i][0]) {
      if (units[i][1] === 'w' && s > 604800 * 8) break;
      return `${Math.floor(s / units[i][0])}${units[i][1]}`;
    }
  }
  return new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
}

export function compact(n: number): string {
  return Intl.NumberFormat(undefined, { notation: 'compact', maximumFractionDigits: 1 }).format(n);
}

export function debounce<T extends unknown[]>(fn: (...args: T) => void, ms: number) {
  let timer: ReturnType<typeof setTimeout> | undefined;
  return (...args: T) => {
    clearTimeout(timer);
    timer = setTimeout(() => fn(...args), ms);
  };
}

/** Center-crops and resizes an image file to a square WebP, for avatars. */
export async function squareWebp(file: File, size: number): Promise<Blob> {
  const bitmap = await createImageBitmap(file);
  const side = Math.min(bitmap.width, bitmap.height);
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = size;
  const ctx = canvas.getContext('2d')!;
  ctx.imageSmoothingQuality = 'high';
  ctx.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, size, size);
  bitmap.close();
  return await new Promise((resolve, reject) =>
    canvas.toBlob((b) => (b ? resolve(b) : reject(new Error('Could not encode image'))), 'image/webp', 0.9),
  );
}
