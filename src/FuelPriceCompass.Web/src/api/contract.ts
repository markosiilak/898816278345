// Compile-time drift check between the hand-written DTO types and the OpenAPI description of the API.
// If the API adds, removes or renames a field, `npm run typecheck` fails here, so the two cannot drift
// apart silently. Regenerate with `npm run api:types` after changing the API.
import type { components } from '@/api/openapi.gen';
import type * as T from '@/api/types';

type Schemas = components['schemas'];

type Assert<C extends true> = C;
type SameKeys<A, B> = [keyof A] extends [keyof B] ? ([keyof B] extends [keyof A] ? true : false) : false;

export type ContractChecks = [
  Assert<SameKeys<T.HealthResponse, Schemas['HealthReport']>>,
  Assert<SameKeys<T.ForecastResponse, Schemas['ForecastResponse']>>,
  Assert<SameKeys<T.ForecastMetrics, Schemas['ForecastMetrics']>>,
  Assert<SameKeys<T.ForecastPoint, Schemas['ForecastPoint']>>,
  Assert<SameKeys<T.RecommendationResponse, Schemas['RecommendationResponse']>>,
  Assert<SameKeys<T.DecompositionResponse, Schemas['DecompositionResponse']>>,
  Assert<SameKeys<T.DecompositionPoint, Schemas['DecompositionPoint']>>,
  Assert<SameKeys<T.SalesResponse, Schemas['SalesResponse']>>,
  Assert<SameKeys<T.SalesMonth, Schemas['SalesMonth']>>,
  Assert<SameKeys<T.SalesSummary, Schemas['SalesSummary']>>,
  Assert<SameKeys<T.CountySalesSummary, Schemas['CountySalesSummary']>>,
  Assert<SameKeys<T.PriceSeries, Schemas['PriceSeries']>>,
  Assert<SameKeys<T.PricePoint, Schemas['PricePoint']>>,
  Assert<SameKeys<T.DemandForecastResponse, Schemas['DemandForecastResponse']>>,
  Assert<SameKeys<T.DemandForecastPoint, Schemas['DemandForecastPoint']>>,
  Assert<SameKeys<T.FeedbackRequest, Schemas['FeedbackRequest']>>,
  Assert<SameKeys<T.AskRequest, Schemas['AskRequest']>>,
  Assert<SameKeys<T.AskResponse, Schemas['AskResponse']>>,
];
