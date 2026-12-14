// Euro98 is retired: the API no longer offers it for prices or forecasts.
export type FuelProduct = 'Euro95' | 'Diesel' | 'HeatingOil' | 'Lpg';

export interface PricePoint {
  week: string;
  eurPerLitre: number;
}

export interface PriceSeries {
  product: string;
  points: PricePoint[];
}

export interface DecompositionPoint {
  week: string;
  retail: number;
  productCost: number;
  excise: number;
  vat: number;
  impliedSpread: number;
}

export interface DecompositionResponse {
  product: string;
  formula: string;
  formulaCode?: string;
  points: DecompositionPoint[];
}

export interface ForecastPoint {
  week: string;
  point: number;
  lower80: number;
  upper80: number;
}

export interface ForecastMetrics {
  model: string;
  mae: number;
  mape: number;
  naiveMae: number;
  naiveMape: number;
  backtestWeeks: number;
  // How many of the consecutive 52-week windows the tree beat the naive baseline on, out of `windows`.
  windowsWon: number;
  windows: number;
}

export interface ForecastResponse {
  product: string;
  modelDescription: string;
  modelCode?: string;
  metrics: ForecastMetrics;
  points: ForecastPoint[];
}

export interface RecommendationResponse {
  product: string;
  currentPrice: number;
  expectedPriceInTwoWeeks: number;
  action: 'wait' | 'fill-now' | 'no-data';
  expectedSavingEur: number;
  rationale: string;
  rationaleCode?: string;
  rationaleParams?: Record<string, number> | null;
}

export interface IngestRun {
  id: number;
  source: string;
  startedAt: string;
  finishedAt: string | null;
  rows: number;
  success: boolean | null;
  message: string | null;
}

export interface HealthResponse {
  status: string;
  retailPrices: number;
  crudePrices: number;
  productPrices: number;
  fxRates: number;
  fuelDemands: number;
  lastIngest: IngestRun | null;
  failedSources: string[];
  fuelSales: number;
  electricityPrices: number;
  // Newest stored date per series (yyyy-MM-dd), and the series that have stopped updating.
  dataAsOf: Record<string, string | null>;
  staleSeries: string[];
}

export interface ElectricityMonth {
  month: string;
  averageCentsPerKwh: number;
  intervals: number;
}

export interface ElectricityMarketResponse {
  months: ElectricityMonth[];
  latestInterval: string | null;
}

export interface SalesMonth {
  month: string;
  euro95: number;
  euro98: number;
  diesel: number;
  priceEuro95: number | null;
  priceDiesel: number | null;
}

export interface SalesSummary {
  latestMonth: string;
  petrolLitres: number;
  dieselLitres: number;
  petrolChangePct: number | null;
  dieselChangePct: number | null;
  share98Pct: number;
}

export interface CountySalesSummary {
  county: string;
  petrolLitres: number;
  petrolChangePct: number | null;
  dieselLitres: number;
  dieselChangePct: number | null;
}

export interface SalesResponse {
  months: SalesMonth[];
  summary: SalesSummary | null;
  counties: CountySalesSummary[];
}

// Body of POST /api/feedback: the advice the reader saw and whether it helped.
export interface FeedbackRequest {
  product: FuelProduct;
  action: 'wait' | 'fill-now';
  helpful: boolean;
  comment?: string;
}

// Body and answer of POST /api/ask. `source` is "gemini" when the text came from the language model and
// "unavailable" when there is no key or the call failed; the page then answers from its own rules.
export interface AskRequest {
  question: string;
  product: FuelProduct;
  language: string;
}

export interface AskResponse {
  answer?: string | null;
  source: string;
}

// One forecasted month of national sales in litres, with an 80% band.
export interface DemandForecastPoint {
  month: string;
  litres: number;
  lower80: number;
  upper80: number;
}

// Monthly sales forecast; modelCode is "tree", "naive" or "no-history".
export interface DemandForecastResponse {
  product: string;
  modelCode: 'tree' | 'naive' | 'no-history';
  mape: number;
  naiveMape: number;
  windowsWon: number;
  windows: number;
  points: DemandForecastPoint[];
}
