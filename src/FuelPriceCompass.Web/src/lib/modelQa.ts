import type {
  DemandForecastResponse,
  ForecastResponse,
  FuelProduct,
  RecommendationResponse,
} from '@/api/types';
import { formatMillions, formatPercent, formatPrice, formatWeek } from '@/lib/format';

// A rule-based answerer for questions about the forecast models. There is no language model behind it:
// a question is matched to one intent by keywords, and the answer is a translated template filled with
// the numbers the API already returns (backtest metrics, window wins, the price signal).

export const INTENTS = ['why', 'accuracy', 'windows', 'forecast', 'signal', 'demand', 'method'] as const;
export type Intent = (typeof INTENTS)[number];

export type Keywords<K extends string> = Record<K, string[]>;

// Lower case and drop diacritics, so "täpsus", "tapsus" and "ТАПСУС" meet in the middle.
export function normalize(text: string): string {
  return text.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '').trim();
}

function score(query: string, words: string[]): number {
  return words.reduce((sum, word) => (word && query.includes(normalize(word)) ? sum + 1 : sum), 0);
}

// The intent with the most keyword hits; on a tie the earlier one in INTENTS wins. Null = no match.
export function detectIntent(query: string, keywords: Keywords<Intent>): Intent | null {
  const text = normalize(query);
  let best: Intent | null = null;
  let bestScore = 0;
  for (const intent of INTENTS) {
    const s = score(text, keywords[intent]);
    if (s > bestScore) {
      best = intent;
      bestScore = s;
    }
  }
  return best;
}

export function detectProduct(query: string, keywords: Keywords<FuelProduct>): FuelProduct | null {
  const text = normalize(query);
  let best: FuelProduct | null = null;
  let bestScore = 0;
  for (const product of Object.keys(keywords) as FuelProduct[]) {
    const s = score(text, keywords[product]);
    if (s > bestScore) {
      best = product;
      bestScore = s;
    }
  }
  return best;
}

export interface Answer {
  // Translation key under `ml.answers`.
  key: string;
  params: Record<string, string | number>;
}

export interface AnswerInput {
  intent: Intent;
  product: FuelProduct;
  productLabel: string;
  // `| undefined` because callers pass TanStack Query `data`, which is undefined while loading.
  forecast?: ForecastResponse | undefined;
  demand?: DemandForecastResponse | undefined;
  recommendation?: RecommendationResponse | undefined;
}

const eur = (value: number) => formatPrice(value);

export function buildAnswer(input: AnswerInput): Answer {
  const { intent, productLabel, forecast, demand, recommendation } = input;
  const product = productLabel;

  switch (intent) {
    case 'why': {
      if (!forecast) return { key: 'unavailable', params: { product } };
      if (forecast.modelCode === 'no-history') return { key: 'whyNoHistory', params: { product } };
      const params = {
        product,
        won: forecast.metrics.windowsWon,
        total: forecast.metrics.windows,
        mape: formatPercent(forecast.metrics.mape),
        naiveMape: formatPercent(forecast.metrics.naiveMape),
      };
      return { key: forecast.modelCode === 'tree' ? 'whyTree' : 'whyNaive', params };
    }
    case 'accuracy': {
      if (!forecast) return { key: 'unavailable', params: { product } };
      const m = forecast.metrics;
      return {
        key: 'accuracy',
        params: {
          product,
          mape: formatPercent(m.mape),
          naiveMape: formatPercent(m.naiveMape),
          mae: eur(m.mae),
          naiveMae: eur(m.naiveMae),
          weeks: m.backtestWeeks,
        },
      };
    }
    case 'windows': {
      if (!forecast) return { key: 'unavailable', params: { product } };
      return {
        key: 'windows',
        params: { product, won: forecast.metrics.windowsWon, total: forecast.metrics.windows },
      };
    }
    case 'forecast': {
      const first = forecast?.points[0];
      const last = forecast?.points[forecast.points.length - 1];
      if (!forecast || !first || !last) return { key: 'unavailable', params: { product } };
      return {
        key: forecast.modelCode === 'tree' ? 'forecastTree' : 'forecastNaive',
        params: {
          product,
          firstWeek: formatWeek(first.week),
          first: eur(first.point),
          lastWeek: formatWeek(last.week),
          last: eur(last.point),
          lower: eur(last.lower80),
          upper: eur(last.upper80),
        },
      };
    }
    case 'signal': {
      if (!recommendation || recommendation.action === 'no-data') {
        return { key: 'unavailable', params: { product } };
      }
      return {
        key: recommendation.action === 'wait' ? 'signalWait' : 'signalNone',
        params: {
          product,
          current: eur(recommendation.currentPrice),
          expected: eur(recommendation.expectedPriceInTwoWeeks),
        },
      };
    }
    case 'demand': {
      if (!demand || demand.modelCode === 'no-history')
        return { key: 'demandUnavailable', params: { product } };
      const first = demand.points[0];
      return {
        key: demand.modelCode === 'tree' ? 'demandTree' : 'demandNaive',
        params: {
          product,
          won: demand.windowsWon,
          total: demand.windows,
          mape: formatPercent(demand.mape),
          naiveMape: formatPercent(demand.naiveMape),
          litres: first ? formatMillions(first.litres) : '–',
        },
      };
    }
    case 'method':
      return { key: 'method', params: {} };
  }
}
