import { describe, expect, it } from 'vitest';
import type { ForecastResponse } from '@/api/types';
import { buildAnswer, detectIntent, detectProduct, normalize } from '@/lib/modelQa';
import type { Intent, Keywords } from '@/lib/modelQa';

const intents: Keywords<Intent> = {
  why: ['miks', 'why'],
  accuracy: ['täpsus', 'mape'],
  windows: ['aken', 'windows'],
  forecast: ['prognoos'],
  signal: ['signaal', 'oota'],
  demand: ['nõudlus', 'müük'],
  method: ['kuidas', 'mudel'],
};

const forecast = (modelCode: 'tree' | 'naive'): ForecastResponse => ({
  product: 'Diesel',
  modelDescription: '',
  modelCode,
  metrics: {
    model: '',
    mae: 0.04,
    mape: 2.4,
    naiveMae: 0.05,
    naiveMape: 2.9,
    backtestWeeks: 312,
    windowsWon: 1,
    windows: 6,
  },
  points: [{ week: '2026-12-14', point: 1.95, lower80: 1.9, upper80: 2 }],
});

describe('modelQa', () => {
  it('ignores case and diacritics', () => {
    expect(normalize('TÄPSUS Nõudlus')).toBe('tapsus noudlus');
  });

  it('picks the intent with the most keyword hits', () => {
    expect(detectIntent('Miks mudel on baseline?', intents)).toBe('why');
    expect(detectIntent('kui suur on tapsus (MAPE)', intents)).toBe('accuracy');
    expect(detectIntent('xyz', intents)).toBeNull();
  });

  it('detects the product and leaves the choice open when none is named', () => {
    const keywords = {
      Euro95: ['95', 'bensiin'],
      Diesel: ['diisel'],
      HeatingOil: ['kütteõli'],
      Lpg: ['lpg'],
    };
    expect(detectProduct('diisli prognoos', { ...keywords, Diesel: ['diisl'] })).toBe('Diesel');
    expect(detectProduct('prognoos', keywords)).toBeNull();
  });

  it('answers from the numbers the API returned', () => {
    const base = { product: 'Diesel' as const, productLabel: 'Diisel' };
    const naive = buildAnswer({ ...base, intent: 'why', forecast: forecast('naive') });
    expect(naive.key).toBe('whyNaive');
    expect(naive.params).toMatchObject({ won: 1, total: 6 });
    expect(buildAnswer({ ...base, intent: 'why', forecast: forecast('tree') }).key).toBe('whyTree');
    expect(buildAnswer({ ...base, intent: 'why' }).key).toBe('unavailable');
    expect(buildAnswer({ ...base, intent: 'method' }).key).toBe('method');
  });
});
