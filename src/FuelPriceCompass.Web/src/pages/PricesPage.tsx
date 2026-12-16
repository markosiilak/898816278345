import { Box, Group, Loader, Select, SimpleGrid, Stack, Text, Title } from '@mantine/core';
import { useIntersection, useLocalStorage } from '@mantine/hooks';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import type { FuelProduct } from '@/api/types';
import { useDecomposition, useDecompositionFeed } from '@/api/queries';
import AnimatedNumber from '@/components/AnimatedNumber';
import Card from '@/components/Card';
import DecompositionChart from '@/components/DecompositionChart';
import ForecastPanel from '@/components/ForecastPanel';
import PriceTimeline from '@/components/PriceTimeline';
import { EmptyState, ErrorState, LoadingArea } from '@/components/States';
import { formatDelta, formatPrice, formatWeekLong, products } from '@/lib/format';
import { tokens } from '@/lib/theme';

const periods = [
  { months: 6, labelKey: 'prices.period6m' },
  { months: 12, labelKey: 'prices.period1y' },
  { months: 24, labelKey: 'prices.period2y' },
];

// The product and the period are the reader's own view settings, so they are kept per browser
// instead of resetting on every navigation or reload.
const PRODUCT_STORAGE_KEY = 'fpc.prices.product';
const PERIOD_STORAGE_KEY = 'fpc.prices.months';
const DEFAULT_PRODUCT: FuelProduct = 'Diesel';
const DEFAULT_MONTHS = 12;

const isProduct = (value: string | undefined): value is FuelProduct =>
  products.some((option) => option.value === value);

const isPeriod = (value: number): boolean => periods.some((period) => period.months === value);

export default function PricesPage() {
  const { t } = useTranslation();
  const productOptions = products.map((option) => ({ value: option.value, label: t(option.labelKey) }));
  const periodOptions = periods.map((period) => ({
    value: String(period.months),
    label: t(period.labelKey),
  }));
  // deserialize validates: a stored product that no longer exists (or a hand-edited key) falls back to
  // the default instead of leaving the page on an empty series. serialize is paired with it so the
  // value round-trips as the bare enum name instead of the JSON-quoted default.
  const [product, setProduct] = useLocalStorage<FuelProduct>({
    key: PRODUCT_STORAGE_KEY,
    defaultValue: DEFAULT_PRODUCT,
    getInitialValueInEffect: false,
    serialize: (value) => value,
    deserialize: (value) => (isProduct(value) ? value : DEFAULT_PRODUCT),
  });

  const [months, setMonths] = useLocalStorage<number>({
    key: PERIOD_STORAGE_KEY,
    defaultValue: DEFAULT_MONTHS,
    getInitialValueInEffect: false,
    serialize: String,
    deserialize: (value) => {
      const parsed = Number(value);
      return isPeriod(parsed) ? parsed : DEFAULT_MONTHS;
    },
  });

  const from = monthsAgo(months);

  const decomposition = useDecomposition(product, from);
  const points = decomposition.data?.points ?? [];

  // The timeline is an infinite feed: 5 weeks per request, more when the sentinel scrolls into view.
  const feed = useDecompositionFeed(product, from);
  const feedPoints = feed.data?.pages.flatMap((page) => page.points) ?? [];
  const { ref: sentinelRef, entry } = useIntersection({ threshold: 0 });
  const { hasNextPage, isFetchingNextPage, fetchNextPage } = feed;

  useEffect(() => {
    if (entry?.isIntersecting && hasNextPage && !isFetchingNextPage) void fetchNextPage();
  }, [entry?.isIntersecting, hasNextPage, isFetchingNextPage, fetchNextPage]);
  const latest = points.at(-1);
  const previous = points.at(-2);
  const delta = latest && previous ? latest.retail - previous.retail : undefined;

  return (
    <Stack gap="sm">
      <Group justify="space-between" align="flex-end" gap="sm">
        <div>
          <Title order={1} fz={{ base: 'title', sm: 'stat' }}>
            {t('prices.title')}
          </Title>
          <Text mt="xxs" size="sm" c="dimmed">
            {t('prices.subtitle')}
          </Text>
        </div>

        <Group gap="sm" align="flex-end">
          <Select
            label={t('prices.product')}
            w={tokens.size.selectProduct}
            radius="md"
            data={productOptions}
            value={product}
            allowDeselect={false}
            onChange={(value) => value && isProduct(value) && setProduct(value)}
          />
          <Select
            label={t('prices.period')}
            w={tokens.size.selectPeriod}
            radius="md"
            data={periodOptions}
            value={String(months)}
            allowDeselect={false}
            onChange={(value) => {
              const parsed = Number(value);
              if (isPeriod(parsed)) setMonths(parsed);
            }}
          />
        </Group>
      </Group>

      <LoadingArea visible={decomposition.isPending} minHeight={tokens.size.loading.page}>
        {decomposition.isError && (
          <ErrorState message={decomposition.error.message} onRetry={() => void decomposition.refetch()} />
        )}

        {decomposition.isSuccess && !latest && <EmptyState message={t('errors.noDataPeriod')} />}

        {latest && (
          <>
            <SimpleGrid cols={{ base: 1, sm: 3 }} spacing="sm">
              <Card title={t('prices.retailPrice')} mb="sm">
                <Group align="baseline" gap="xs">
                  <Text fz="stat" fw={800} lh="tight" c="navy.6">
                    <AnimatedNumber value={latest.retail} format={formatPrice} />
                  </Text>
                  <Text size="sm" c="dimmed">
                    €/l
                  </Text>
                </Group>
                <Text mt="xxs" size="xs" c="dimmed">
                  {formatWeekLong(latest.week)}
                </Text>
              </Card>

              <Card title={t('prices.change')} mb="sm">
                <Text
                  fz="stat"
                  fw={800}
                  lh="tight"
                  c={
                    delta === undefined
                      ? 'navy.6'
                      : delta > 0
                        ? 'danger.6'
                        : delta < 0
                          ? 'positive.7'
                          : 'dimmed'
                  }
                >
                  {delta === undefined ? '—' : <AnimatedNumber value={delta} format={formatDelta} />}
                </Text>
                <Text mt="xxs" size="xs" c="dimmed">
                  {t('common.vsLastWeek')}
                </Text>
              </Card>

              <Card title={t('prices.formula')} mb="sm">
                <Text size="sm" c="dimmed">
                  {t('formula.decomposition')}
                </Text>
                <Text mt="xs" size="xs" c="dimmed">
                  {t('prices.formulaNote')}
                </Text>
              </Card>
            </SimpleGrid>

            <Card
              title={t('prices.breakdownOverTime')}
              description={t('prices.weeksCount', { count: points.length })}
              mb="sm"
            >
              <DecompositionChart points={points} />
            </Card>

            <Card title={t('prices.forecastTitle')} description={t('prices.forecastDesc')} mb="sm">
              <ForecastPanel product={product} />
            </Card>

            <Card
              title={t('prices.timelineTitle')}
              description={t('prices.timelineDesc', { count: feedPoints.length })}
              mb="sm"
            >
              <LoadingArea visible={feed.isPending} minHeight={tokens.size.loading.feed}>
                {feed.isError && (
                  <ErrorState message={feed.error.message} onRetry={() => void feed.refetch()} />
                )}
                {feed.isSuccess && feedPoints.length === 0 && <EmptyState message={t('common.noData')} />}

                {feedPoints.length > 0 && <PriceTimeline points={feedPoints} />}
              </LoadingArea>

              <Box ref={sentinelRef} h={1} />
              {feed.isFetchingNextPage && (
                <Group justify="center" py="md">
                  <Loader size="sm" color="navy" />
                </Group>
              )}
              {feedPoints.length > 0 && !feed.hasNextPage && (
                <Text size="xs" c="dimmed" ta="center" py="sm">
                  {t('common.allWeeksLoaded')}
                </Text>
              )}
            </Card>
          </>
        )}
      </LoadingArea>
    </Stack>
  );
}

function monthsAgo(months: number): string {
  const date = new Date();
  date.setMonth(date.getMonth() - months);
  return date.toISOString().slice(0, 10);
}
