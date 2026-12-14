import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { api } from '@/api/client';
import type { FuelProduct } from '@/api/types';

// The server keeps forecasts until the next ingest and the data changes at most weekly, so the model
// answers (which cost seconds on a cold server cache) are reused in the browser for ten minutes.
const MODEL_STALE_MS = 10 * 60_000;

export const useHealth = () =>
  useQuery({
    queryKey: ['health'],
    queryFn: ({ signal }) => api.health(signal),
  });

export const useDecomposition = (product: FuelProduct, from?: string) =>
  useQuery({
    queryKey: ['decomposition', product, from ?? 'default'],
    queryFn: ({ signal }) => api.decomposition(product, from, undefined, signal),
  });

// Timeline feed: the API pages the series, so a long history never has to be downloaded at once.
export const FEED_PAGE_SIZE = 5;

export const useDecompositionFeed = (product: FuelProduct, from?: string) =>
  useInfiniteQuery({
    queryKey: ['decomposition-feed', product, from ?? 'default'],
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) =>
      api.decomposition(product, from, { take: FEED_PAGE_SIZE, offset: pageParam, order: 'desc' }, signal),
    // A short page means there is nothing older left.
    getNextPageParam: (lastPage, allPages) =>
      lastPage.points.length === FEED_PAGE_SIZE ? allPages.length * FEED_PAGE_SIZE : undefined,
  });

// The forecast refits a walk-forward backtest on the server (~5 s on a cache miss) and the API warms
// it per product, so this query is not refetched on window focus and does not retry aggressively.
export const useForecast = (product: FuelProduct, horizon = 4) =>
  useQuery({
    queryKey: ['forecast', product, horizon],
    queryFn: ({ signal }) => api.forecast(product, horizon, signal),
    retry: 0,
    staleTime: MODEL_STALE_MS,
  });

export const useRecommendation = (product: FuelProduct, tank = 50) =>
  useQuery({
    queryKey: ['recommendation', product, tank],
    queryFn: ({ signal }) => api.recommendation(product, tank, signal),
    retry: 0,
    staleTime: MODEL_STALE_MS,
  });

export const usePrices = (product: FuelProduct, from?: string) =>
  useQuery({
    queryKey: ['prices', product, from ?? 'default'],
    queryFn: ({ signal }) => api.prices(product, from, signal),
  });

export const useDemandForecast = (product: 'Euro95' | 'Diesel') =>
  useQuery({
    queryKey: ['demand-forecast', product],
    queryFn: ({ signal }) => api.demandForecast(product, 6, signal),
    staleTime: MODEL_STALE_MS,
  });

export const useSales = (months: number) =>
  useQuery({
    queryKey: ['sales', months],
    queryFn: ({ signal }) => api.sales(months, signal),
  });

// Spot prices arrive once a day, so a long stale window is fine.
export const useElectricity = (months: number) =>
  useQuery({
    queryKey: ['electricity', months],
    queryFn: ({ signal }) => api.electricity(months, signal),
    staleTime: 60 * 60_000,
  });
