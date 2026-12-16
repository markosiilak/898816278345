import i18n from '@/lib/i18n';
import type {
  AskRequest,
  AskResponse,
  DecompositionResponse,
  DemandForecastResponse,
  ElectricityMarketResponse,
  ForecastResponse,
  FuelProduct,
  HealthResponse,
  PriceSeries,
  FeedbackRequest,
  RecommendationResponse,
  SalesResponse,
} from '@/api/types';

// Relative URLs work both in dev (Vite proxies /api to the API) and in production (Caddy splits
// /api to Kestrel and everything else to the static bundle).
// The API sits under the same folder as the bundle (BASE_URL, e.g. /fuel), so the default is that folder.
const baseUrl = import.meta.env.VITE_API_BASE_URL ?? import.meta.env.BASE_URL.replace(/\/$/, '');

// An API failure that keeps its HTTP status, so a caller can tell "too many requests" from other errors.
export class ApiStatusError extends Error {
  status: number;

  constructor(message: string, status: number) {
    super(message);
    this.status = status;
  }
}

async function postJson<T>(path: string, body: unknown): Promise<T | undefined> {
  const response = await fetch(`${baseUrl}${path}`, {
    method: 'POST',
    headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });

  if (!response.ok) {
    const text = await response.text().catch(() => '');
    if (text) console.warn(`[api] ${path} -> ${response.status}: ${text}`);
    throw new ApiStatusError(i18n.t('errors.apiStatus', { status: response.status }), response.status);
  }

  // Some endpoints answer with an empty body (201 Created); parsing it as JSON would fail.
  const text = await response.text();
  return text ? (JSON.parse(text) as T) : undefined;
}

async function getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(`${baseUrl}${path}`, {
    signal: signal ?? null,
    headers: { Accept: 'application/json' },
  });

  if (!response.ok) {
    // The body is server text (often English or a stack trace), so it is logged for developers and
    // the visitor always gets the translated message.
    const body = await response.text().catch(() => '');
    if (body) console.warn(`[api] ${path} -> ${response.status}: ${body}`);
    throw new Error(i18n.t('errors.apiStatus', { status: response.status }));
  }

  return (await response.json()) as T;
}

function withFrom(path: string, from?: string): string {
  return from ? `${path}${path.includes('?') ? '&' : '?'}from=${from}` : path;
}

export const api = {
  health: (signal?: AbortSignal) => getJson<HealthResponse>('/api/health', signal),

  prices: (product: FuelProduct, from?: string, signal?: AbortSignal) =>
    getJson<PriceSeries>(withFrom(`/api/prices?product=${product}`, from), signal),

  sales: (months: number, signal?: AbortSignal) =>
    getJson<SalesResponse>(`/api/sales?months=${months}`, signal),

  electricity: (months: number, signal?: AbortSignal) =>
    getJson<ElectricityMarketResponse>(`/api/electricity?months=${months}`, signal),

  decomposition: (
    product: FuelProduct,
    from?: string,
    paging?: { take?: number; offset?: number; order?: 'asc' | 'desc' },
    signal?: AbortSignal,
  ) => {
    const params = new URLSearchParams({ product });
    if (from) params.set('from', from);
    if (paging?.take) params.set('take', String(paging.take));
    if (paging?.offset) params.set('offset', String(paging.offset));
    if (paging?.order) params.set('order', paging.order);
    return getJson<DecompositionResponse>(`/api/decomposition?${params}`, signal);
  },

  forecast: (product: FuelProduct, horizon = 4, signal?: AbortSignal) =>
    getJson<ForecastResponse>(`/api/forecast?product=${product}&horizon=${horizon}`, signal),

  demandForecast: (product: 'Euro95' | 'Diesel', horizon = 6, signal?: AbortSignal) =>
    getJson<DemandForecastResponse>(`/api/demand-forecast?product=${product}&horizon=${horizon}`, signal),

  feedback: (body: FeedbackRequest) => postJson<unknown>('/api/feedback', body),

  ask: (body: AskRequest) => postJson<AskResponse>('/api/ask', body),

  recommendation: (product: FuelProduct, tank = 50, signal?: AbortSignal) =>
    getJson<RecommendationResponse>(`/api/recommendation?product=${product}&tank=${tank}`, signal),
};
