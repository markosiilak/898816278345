import { describe, expect, it } from 'vitest';
import et from '@/locales/et.json';
import en from '@/locales/en.json';
import ru from '@/locales/ru.json';

// Flattens nested translation objects to dotted keys, e.g. "map.legend".
function keys(obj: Record<string, unknown>, prefix = ''): string[] {
  return Object.entries(obj).flatMap(([key, value]) =>
    typeof value === 'object' && value !== null
      ? keys(value as Record<string, unknown>, `${prefix}${key}.`)
      : [`${prefix}${key}`],
  );
}

describe('translations', () => {
  const base = keys(et).sort();

  it.each([
    ['en', en],
    ['ru', ru],
  ])('%s has exactly the same keys as et', (_name, locale) => {
    expect(keys(locale).sort()).toEqual(base);
  });

  it('has no empty values', () => {
    const empty = base.filter((k) => {
      const value = k.split('.').reduce<unknown>((o, p) => (o as Record<string, unknown>)[p], et);
      return typeof value !== 'string' || value.trim() === '';
    });
    expect(empty).toEqual([]);
  });
});
