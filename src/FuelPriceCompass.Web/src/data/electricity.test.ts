import { describe, expect, it } from 'vitest';
import { PACKAGES, cheapestFixedDay, summarizeMarket } from '@/data/electricity';

const months = [
  { month: '2025-12-01', averageCentsPerKwh: 7.4 },
  { month: '2026-01-01', averageCentsPerKwh: 15.4 },
  { month: '2026-02-01', averageCentsPerKwh: 10 },
];

describe('electricity market summary', () => {
  it('takes the latest month and the mean of the months present', () => {
    const summary = summarizeMarket(months);
    expect(summary?.latestMonth).toBe('2026-02-01');
    expect(summary?.latestAverage).toBe(10);
    expect(summary?.average12m).toBeCloseTo((7.4 + 15.4 + 10) / 3, 6);
  });

  it('uses only the last twelve months', () => {
    const many = Array.from({ length: 14 }, (_, i) => ({
      month: `2025-${String(i + 1).padStart(2, '0')}-01`,
      averageCentsPerKwh: i < 2 ? 100 : 10,
    }));
    expect(summarizeMarket(many)?.average12m).toBe(10);
  });

  it('leaves out the month still in progress', () => {
    const withPartial = [...months, { month: '2026-03-01', averageCentsPerKwh: 99 }];
    const summary = summarizeMarket(withPartial, '2026-03-01');
    expect(summary?.latestMonth).toBe('2026-02-01');
    expect(summary?.latestAverage).toBe(10);
  });

  it('returns null without data', () => {
    expect(summarizeMarket([])).toBeNull();
  });
});

describe('cheapest fixed package', () => {
  it('picks the lowest day price among fixed packages only', () => {
    expect(cheapestFixedDay(PACKAGES)?.id).toBe('fixedTerm');
  });

  it('returns null when no fixed package exists', () => {
    expect(cheapestFixedDay(PACKAGES.filter((p) => p.kind !== 'fixed'))).toBeNull();
  });
});
