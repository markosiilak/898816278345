import { Box, Button, Card, Code, Divider, Grid, Group, Stack, Text, Title } from '@mantine/core';
import { Carousel } from '@mantine/carousel';
import Autoplay from 'embla-carousel-autoplay';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';

// Mantine Charts renders through Recharts (~200 kB gzipped), so the trend chart gets its own chunk
// instead of pushing the charting library into the first paint.
const PriceTrendChart = lazy(() => import('@/components/PriceTrendChart'));
const CountyMap = lazy(() => import('@/components/CountyMap'));
import { Link } from 'react-router-dom';
import type { FuelProduct } from '@/api/types';
import { useDecomposition, useElectricity, useHealth, usePrices, useSales } from '@/api/queries';
import AnimatedNumber from '@/components/AnimatedNumber';
import AnimatedReveal from '@/components/AnimatedReveal';
import CardBox from '@/components/Card';
import RevealOnScroll from '@/components/RevealOnScroll';
import { Suspense, lazy } from 'react';
import { EmptyState, ErrorState, LoadingArea } from '@/components/States';
import { summarizeMarket } from '@/data/electricity';
import { seriesColors } from '@/lib/colors';
import {
  formatCents,
  formatCount,
  formatDateTime,
  formatDelta,
  formatMillions,
  formatMonth,
  formatPrice,
  formatWeekLong,
  productLabel,
} from '@/lib/format';
import { tokens } from '@/lib/theme';
import { useCarouselLabels } from '@/lib/useCarouselLabels';

const heroProducts: FuelProduct[] = ['Diesel', 'Euro95', 'HeatingOil', 'Lpg'];

const componentRows = [
  { key: 'productCost', labelKey: 'components.productCostNymex', color: seriesColors.crude },
  { key: 'excise', labelKey: 'components.excise', color: seriesColors.excise },
  { key: 'vat', labelKey: 'components.vatLong', color: seriesColors.vat },
  {
    key: 'impliedSpread',
    labelKey: 'components.spreadLong',
    color: seriesColors.spread,
  },
] as const;

export default function HomePage() {
  const { t } = useTranslation();
  const [activeProductIndex, setActiveProductIndex] = useState(0);
  const carouselRoot = useRef<HTMLDivElement>(null);
  useCarouselLabels(carouselRoot);
  const activeProduct = heroProducts[activeProductIndex] ?? 'Diesel';
  const from = monthsAgo(12);

  const health = useHealth();
  const decomposition = useDecomposition(activeProduct, from);
  const prices = usePrices('Diesel', from);

  const points = decomposition.data?.points ?? [];
  const latest = points.at(-1);

  // Rotate the product shown in the "Viimane nädal" card every 3 seconds.
  const [autoplay] = useState(() => Autoplay({ delay: 3000, stopOnInteraction: false }));

  return (
    <Stack gap="sm">
      <Card
        radius="lg"
        p={{ base: 'lg', sm: 'xxxl' }}
        style={{
          border: 'none',
          background: tokens.hero.gradient,
        }}
      >
        <Text size="xs" fw={700} tt="uppercase" c="navy.6" style={{ letterSpacing: tokens.tracking.eyebrow }}>
          {t('home.eyebrow')}
        </Text>
        <Title order={1} mt="sm" maw={tokens.size.measureWide}>
          {t('home.title')}
        </Title>
        <Text mt="md" maw={tokens.size.measure} fz="lg" c="gray.8">
          {t('home.subtitle')}
        </Text>
        <Group mt="xl" gap="lg">
          <Button
            component={Link}
            to="/prices"
            size="md"
            color="brand"
            px={{ base: 'md', sm: 'xl' }}
            py="xs"
            w={{ base: '100%', sm: 'auto' }}
            style={{ whiteSpace: 'normal', height: 'auto', minHeight: tokens.size.touchTarget }}
          >
            {t('home.ctaPrices')}
          </Button>
          <Code c="navy.6" bg="transparent" fz="sm">
            {t('home.formulaShort')}
          </Code>
        </Group>
      </Card>

      <Grid gap="sm">
        <Grid.Col span={{ base: 12, lg: 8 }}>
          <CardBox
            title={t('home.latestWeek')}
            description={t('home.rotates', { product: productLabel(activeProduct) })}
          >
            {/* One frame, two halves: both follow activeProductIndex, so they change together. */}
            <Grid gap="md">
              <Grid.Col span={{ base: 12, sm: 6 }}>
                <Box ref={carouselRoot}>
                  <Carousel
                    withIndicators
                    withControls={false}
                    height={tokens.size.carousel}
                    slideSize="100%"
                    emblaOptions={{ loop: true, align: 'start' }}
                    plugins={[autoplay]}
                    onSlideChange={setActiveProductIndex}
                  >
                    {heroProducts.map((product, index) => (
                      <Carousel.Slide key={product}>
                        <LatestWeekSlide
                          product={product}
                          from={from}
                          active={index === activeProductIndex}
                        />
                      </Carousel.Slide>
                    ))}
                  </Carousel>
                </Box>

                <Button
                  component={Link}
                  to="/prices"
                  variant="subtle"
                  size="compact-sm"
                  color="navy"
                  mt="sm"
                  w="fit-content"
                >
                  {t('home.viewBreakdown')}
                </Button>
              </Grid.Col>
              <Grid.Col span={{ base: 12, sm: 6 }}>
                <Box bg="gray.0" p="md" style={{ borderRadius: 'var(--mantine-radius-md)' }}>
                  <Title order={3} size="h5">
                    {t('home.components')}
                  </Title>
                  <Text size="xs" c="dimmed" mb="sm">
                    {t('home.componentsDesc', { product: productLabel(activeProduct) })}
                  </Text>
                  <LoadingArea visible={decomposition.isPending} minHeight={tokens.size.loading.components}>
                    {decomposition.isError && (
                      <ErrorState
                        message={decomposition.error.message}
                        onRetry={() => void decomposition.refetch()}
                      />
                    )}
                    {latest && (
                      <AnimatedReveal trigger={activeProduct}>
                        <Stack gap="xs">
                          {componentRows.map((row) => (
                            <Group key={row.key} justify="space-between" gap="sm" wrap="nowrap">
                              <Group gap="xs" wrap="nowrap">
                                <Box
                                  w={tokens.size.dot}
                                  h={tokens.size.dot}
                                  style={{ borderRadius: '50%', background: row.color }}
                                />
                                <Text size="sm" c="dimmed">
                                  {row.key === 'productCost' && activeProduct === 'Lpg'
                                    ? t('components.productCostBrent')
                                    : t(row.labelKey)}
                                </Text>
                              </Group>
                              <Text size="sm" fw={600}>
                                <AnimatedNumber value={latest[row.key]} format={formatPrice} />
                              </Text>
                            </Group>
                          ))}
                        </Stack>
                      </AnimatedReveal>
                    )}
                  </LoadingArea>
                </Box>
              </Grid.Col>
            </Grid>
          </CardBox>
        </Grid.Col>

        <Grid.Col span={{ base: 12, lg: 4 }}>
          <CardBox title={t('home.dataStatus')} description={t('home.dataStatusDesc')}>
            <LoadingArea visible={health.isPending} minHeight={tokens.size.loading.status}>
              {health.isError && (
                <ErrorState message={health.error.message} onRetry={() => void health.refetch()} />
              )}
              {health.data && (
                <Stack gap="xs">
                  <HealthRow label={t('home.retailRows')} value={health.data.retailPrices} />
                  <HealthRow label={t('home.brentQuotes')} value={health.data.crudePrices} />
                  <HealthRow label={t('home.productQuotes')} value={health.data.productPrices} />
                  <HealthRow label={t('home.fxRates')} value={health.data.fxRates} />
                  <HealthRow label={t('home.demandRows')} value={health.data.fuelDemands} />
                  <HealthRow label={t('home.salesRows')} value={health.data.fuelSales ?? 0} />
                  {health.data.lastIngest && (
                    <>
                      <Divider />
                      <Text size="xs" c="dimmed">
                        {t('home.lastIngest', {
                          source: t(`ingestSources.${health.data.lastIngest.source}`, {
                            defaultValue: health.data.lastIngest.source,
                          }),
                          when: formatDateTime(
                            health.data.lastIngest.finishedAt ?? health.data.lastIngest.startedAt,
                          ),
                        })}
                      </Text>
                      <Text size="xs" c={health.data.failedSources?.length ? 'danger.6' : 'dimmed'}>
                        {health.data.failedSources?.length
                          ? t('home.failedSources', { sources: health.data.failedSources.join(', ') })
                          : t('home.allSourcesOk')}
                      </Text>
                      {health.data.staleSeries?.length > 0 && (
                        <Text size="xs" c="danger.6">
                          {t('home.staleSeries', { series: health.data.staleSeries.join(', ') })}
                        </Text>
                      )}
                    </>
                  )}
                </Stack>
              )}
            </LoadingArea>
          </CardBox>
        </Grid.Col>
      </Grid>

      <CardBox
        title={t('home.priceTrend')}
        description={t('home.priceTrendDesc')}
        action={
          <Button component={Link} to="/prices" variant="subtle" size="compact-sm" color="navy">
            {t('home.fullSeries')}
          </Button>
        }
      >
        <LoadingArea visible={prices.isPending} minHeight={tokens.size.chartSmall}>
          {prices.isError && (
            <ErrorState message={prices.error.message} onRetry={() => void prices.refetch()} />
          )}
          {prices.data && prices.data.points.length > 0 && (
            <Suspense fallback={<Box h={tokens.size.chartSmall} />}>
              <PriceTrendChart points={prices.data.points} />
            </Suspense>
          )}
          {prices.data && prices.data.points.length === 0 && <EmptyState message={t('common.noData')} />}
        </LoadingArea>
      </CardBox>

      <CountyMapCard />

      <OtherPages />
    </Stack>
  );
}

// The county map from /demand, so the regional picture is visible from the front page.
function CountyMapCard() {
  const { t } = useTranslation();
  const sales = useSales(36);

  return (
    <RevealOnScroll>
      <CardBox
        title={t('home.mapTitle')}
        description={t('home.mapDesc')}
        action={
          <Button component={Link} to="/demand" variant="subtle" size="compact-sm" color="navy">
            {t('home.openPage')}
          </Button>
        }
      >
        <LoadingArea visible={sales.isPending} minHeight={tokens.size.panel}>
          {sales.isError && <ErrorState message={sales.error.message} onRetry={() => void sales.refetch()} />}
          {sales.isSuccess && sales.data.counties.length === 0 && <EmptyState message={t('common.noData')} />}
          {sales.isSuccess && sales.data.counties.length > 0 && (
            <Suspense fallback={<Box h={tokens.size.panel} />}>
              <CountyMap counties={sales.data.counties} />
            </Suspense>
          )}
        </LoadingArea>
      </CardBox>
    </RevealOnScroll>
  );
}

// Short teasers for the demand and electricity pages, so they can be found from the front page.
function OtherPages() {
  const { t } = useTranslation();
  const sales = useSales(36);
  const summary = sales.data?.summary;
  const electricity = useElectricity(16);
  const market = summarizeMarket(electricity.data?.months ?? []);

  return (
    <Stack gap="sm">
      <Title order={2} size="h4">
        {t('home.moreTitle')}
      </Title>
      <Grid gap="sm">
        <Grid.Col span={{ base: 12, sm: 6 }}>
          <RevealOnScroll>
            <CardBox
              h="100%"
              title={t('nav.demand')}
              description={t('home.demandTeaserDesc')}
              action={
                <Button component={Link} to="/demand" variant="subtle" size="compact-sm" color="navy">
                  {t('home.openPage')}
                </Button>
              }
            >
              <LoadingArea visible={sales.isPending} minHeight={tokens.size.loading.status}>
                {sales.isError && (
                  <ErrorState message={sales.error.message} onRetry={() => void sales.refetch()} />
                )}
                {sales.isSuccess && !summary && <EmptyState message={t('common.noData')} />}
                {summary && (
                  <Stack gap="xs">
                    <FactRow
                      label={t('demand.petrol12m')}
                      value={`${formatMillions(summary.petrolLitres)} ${t('common.millionLitres')}`}
                    />
                    <FactRow
                      label={t('demand.diesel12m')}
                      value={`${formatMillions(summary.dieselLitres)} ${t('common.millionLitres')}`}
                    />
                  </Stack>
                )}
              </LoadingArea>
            </CardBox>
          </RevealOnScroll>
        </Grid.Col>

        <Grid.Col span={{ base: 12, sm: 6 }}>
          <RevealOnScroll delay={80}>
            <CardBox
              h="100%"
              title={t('nav.electricity')}
              description={t('home.electricityTeaserDesc')}
              action={
                <Button component={Link} to="/electricity" variant="subtle" size="compact-sm" color="navy">
                  {t('home.openPage')}
                </Button>
              }
            >
              <LoadingArea visible={electricity.isPending} minHeight={tokens.size.loading.status}>
                {electricity.isError && (
                  <ErrorState
                    message={electricity.error.message}
                    onRetry={() => void electricity.refetch()}
                  />
                )}
                {electricity.isSuccess && !market && <EmptyState message={t('common.noData')} />}
                {market && (
                  <Stack gap="xs">
                    <FactRow
                      label={`${t('electricity.latestMonth')} (${formatMonth(market.latestMonth)})`}
                      value={`${formatCents(market.latestAverage)} ${t('electricity.marketUnit')}`}
                    />
                    <FactRow
                      label={t('electricity.avg12m')}
                      value={`${formatCents(market.average12m)} ${t('electricity.marketUnit')}`}
                    />
                  </Stack>
                )}
              </LoadingArea>
            </CardBox>
          </RevealOnScroll>
        </Grid.Col>
      </Grid>
    </Stack>
  );
}

function FactRow({ label, value }: { label: string; value: string }) {
  return (
    <Group justify="space-between" gap="sm" wrap="nowrap">
      <Text size="sm" c="dimmed">
        {label}
      </Text>
      <Text size="sm" fw={600} ta="right">
        {value}
      </Text>
    </Group>
  );
}

interface LatestWeekSlideProps {
  product: FuelProduct;
  from: string;
  active: boolean;
}

function LatestWeekSlide({ product, from, active }: LatestWeekSlideProps) {
  const { t } = useTranslation();
  const decomposition = useDecomposition(product, from);
  const points = decomposition.data?.points ?? [];
  const latest = points.at(-1);
  const previous = points.at(-2);
  const delta = latest && previous ? latest.retail - previous.retail : undefined;

  return (
    <AnimatedReveal trigger={active}>
      <LoadingArea visible={decomposition.isPending} minHeight={tokens.size.loading.latest}>
        <Stack gap="xxs">
          <Text size="xs" fw={700} tt="uppercase" c="navy.6" style={{ letterSpacing: tokens.tracking.label }}>
            {productLabel(product)}
          </Text>

          {decomposition.isError && (
            <ErrorState message={decomposition.error.message} onRetry={() => void decomposition.refetch()} />
          )}
          {decomposition.isSuccess && !latest && <EmptyState message={t('common.noData')} />}

          {latest && (
            <>
              <Group align="baseline" gap="xs">
                <Text fz="display" fw={800} lh="tight" c="navy.6">
                  <AnimatedNumber value={latest.retail} format={formatPrice} />
                </Text>
                <Text size="sm" c="dimmed">
                  €/l
                </Text>
              </Group>
              <Text size="xs" c="dimmed">
                {formatWeekLong(latest.week)}
              </Text>
              {delta !== undefined && (
                <Text size="sm" c={delta > 0 ? 'danger.6' : delta < 0 ? 'positive.7' : 'dimmed'}>
                  <AnimatedNumber value={delta} format={formatDelta} /> {t('common.vsLastWeek')}
                </Text>
              )}
            </>
          )}
        </Stack>
      </LoadingArea>
    </AnimatedReveal>
  );
}

function HealthRow({ label, value }: { label: string; value: number }) {
  return (
    <Group justify="space-between" gap="sm">
      <Text size="sm" c="dimmed">
        {label}
      </Text>
      <Text size="sm" fw={600}>
        <AnimatedNumber value={value} format={formatCount} duration={tokens.motion.countUpSlowMs} />
      </Text>
    </Group>
  );
}

function monthsAgo(months: number): string {
  const date = new Date();
  date.setMonth(date.getMonth() - months);
  return date.toISOString().slice(0, 10);
}
