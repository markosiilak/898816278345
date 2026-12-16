import { describe, expect, it } from 'vitest';
import { formatDelta, formatPrice, formatPercent, labelText } from '@/lib/format';

describe('formatPrice', () => {
  it('always shows three decimals with an Estonian decimal comma', () => {
    expect(formatPrice(1.955)).toBe('1,955');
    expect(formatPrice(2)).toBe('2,000');
  });
});

describe('formatDelta', () => {
  it('signs the change and appends the unit', () => {
    expect(formatDelta(0.009)).toBe('+0,009 €/l');
    expect(formatDelta(-0.055)).toBe('−0,055 €/l');
    expect(formatDelta(0)).toBe('0,000 €/l');
    expect(formatDelta(0.0002)).toBe('0,000 €/l');
    expect(formatDelta(-0.0002)).toBe('0,000 €/l');
  });
});

describe('formatPercent', () => {
  it('uses one decimal and a percent sign', () => {
    expect(formatPercent(2.7427)).toBe('2,7%');
  });
});

describe('labelText', () => {
  it('keeps strings and numbers', () => {
    expect(labelText('2026-03')).toBe('2026-03');
    expect(labelText(5)).toBe('5');
  });

  it('turns anything else into an empty string', () => {
    expect(labelText(undefined)).toBe('');
    expect(labelText(null)).toBe('');
    expect(labelText({})).toBe('');
  });
});
