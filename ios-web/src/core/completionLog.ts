import type { CompletionEntry } from './types';

export interface CompletionMergeResult {
  entries: CompletionEntry[];
  addedCount: number;
}

export function parseCompletionLines(ndjsonText: string | null | undefined): CompletionEntry[] {
  if (!ndjsonText || !ndjsonText.trim()) return [];
  const cleaned = ndjsonText.replace(/^\uFEFF/, '');
  const list: CompletionEntry[] = [];
  for (const line of cleaned.split(/\r?\n/)) {
    if (!line.trim()) continue;
    try {
      const obj = JSON.parse(line) as Partial<CompletionEntry>;
      if (typeof obj.id === 'string' && typeof obj.at === 'string') {
        list.push({
          id: obj.id,
          for: typeof obj.for === 'string' ? obj.for : null,
          at: obj.at,
          done: Boolean(obj.done),
        });
      }
    } catch {
      // skip corrupted line gracefully
    }
  }
  return list;
}

export function formatCompletionLines(entries: CompletionEntry[]): string {
  if (entries.length === 0) return '';
  return (
    entries
      .map((e) =>
        JSON.stringify({
          id: e.id,
          for: e.for ?? null,
          at: e.at,
          done: Boolean(e.done),
        }),
      )
      .join('\n') + '\n'
  );
}

function entryKey(e: CompletionEntry): string {
  return `${e.id}\u0000${e.for ?? ''}\u0000${e.at}\u0000${e.done ? '1' : '0'}`;
}

export function mergeCompletionEntries(
  current: CompletionEntry[],
  incoming: CompletionEntry[],
): CompletionMergeResult {
  const seen = new Set<string>();
  const combined: CompletionEntry[] = [];

  for (const item of current) {
    seen.add(entryKey(item));
    combined.push(item);
  }

  let addedCount = 0;
  for (const item of incoming) {
    const key = entryKey(item);
    if (!seen.has(key)) {
      seen.add(key);
      combined.push(item);
      addedCount++;
    }
  }

  if (addedCount === 0) {
    return { entries: [...current], addedCount: 0 };
  }

  combined.sort((a, b) => (a.at < b.at ? -1 : a.at > b.at ? 1 : 0));
  return { entries: combined, addedCount };
}
