import { LineChart } from '@mantine/charts';
import {
  Badge,
  Center,
  Loader,
  SegmentedControl,
  SimpleGrid,
  Stack,
  Table,
  Tabs,
  Text,
  Title,
  Transition,
} from '@mantine/core';
import { useReducedMotion } from '@mantine/hooks';
import { Suspense, lazy, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { ReactNode } from 'react';
import { useSales } from '@/api/queries';
import AnimatedNumber from '@/components/AnimatedNumber';
import Card from '@/components/Card';
import DemandForecast from '@/components/DemandForecast';
import type { Product } from '@/components/DemandForecast';
import { EmptyState, ErrorState, LoadingArea } from '@/components/States';
import { salesColors } from '@/lib/colors';
import { formatMillions, formatMonth, formatPercent, formatPrice, labelText } from '@/lib/format';
import { tokens } from '@/lib/theme';

// The county map is a small SVG; it is still lazy so its code is only fetched when the Kaart tab opens.
const CountyMap = lazy(() => import('@/components/CountyMap'));

const MONTHS = 36;

// Both charts share the month axis; litres and euros stay in separate charts instead of two y-scales.
const chartProps = {
  dataKey: 'month',
  curveType: 'monotone' as const,
  strokeWidth: tokens.plot.lineWidth,
  withDots: true,
  dotProps: {
    r: tokens.plot.dotRadius,
    strokeWidth: tokens.plot.dotStroke,
    fill: 'var(--mantine-color-white)',
  },
  withLegend: true,
  gridAxis: 'y' as const,
  tickLine: 'none' as const,
  xAxisProps: { tickFormatter: formatMonth, minTickGap: tokens.plot.tickGap },
  tooltipProps: {
    labelFormatter: (label: unknown) =>
      /^\d{4}-/.test(labelText(label)) ? formatMonth(labelText(label)) : labelText(label),
  },
  legendProps: { verticalAlign: 'bottom' as const },
};

export default function DemandPage() {
  const { t } = useTranslation();
  const volumeSeries = [
    { name: 'euro95', label: t('products.Euro95'), color: salesColors.euro95 },
    { name: 'euro98', label: t('products.Euro98'), color: salesColors.euro98 },
    { name: 'diesel', label: t('products.Diesel'), color: salesColors.diesel },
  ];
  const priceSeries = [
    { name: 'priceEuro95', label: t('products.Euro95'), color: salesColors.euro95 },
    { name: 'priceDiesel', label: t('products.Diesel'), color: salesColors.diesel },
  ];
  const sales = useSales(MONTHS);
  const summary = sales.data?.summary;
  const [forecastProduct, setForecastProduct] = useState<Product>('Diesel');

  return (
    <Stack gap="sm">
      <div>
        <Title order={1} fz={{ base: 'title', sm: 'stat' }}>
          {t('demand.title')}
        </Title>
        <Text mt="xxs" size="sm" c="dimmed">
          {t('demand.subtitle')}
        </Text>
      </div>

      <LoadingArea visible={sales.isPending} minHeight={tokens.size.loading.page}>
        {sales.isError && <ErrorState message={sales.error.message} onRetry={() => void sales.refetch()} />}
        {sales.isSuccess && !summary && <EmptyState message={t('errors.noSalesData')} />}

        {sales.data && summary && (
          <Stack gap="sm">
            <SimpleGrid cols={{ base: 1, sm: 3 }} spacing="sm">
              <Total
                title={t('demand.petrol12m')}
                litres={summary.petrolLitres}
                change={summary.petrolChangePct}
              />
              <Total
                title={t('demand.diesel12m')}
                litres={summary.dieselLitres}
                change={summary.dieselChangePct}
              />
              <Card title={t('demand.share98')}>
                <Text fz="stat" fw={800} lh="tight" c="navy.6">
                  {formatPercent(summary.share98Pct)}
                </Text>
                <Text mt="xxs" size="xs" c="dimmed">
                  {t('demand.share98Desc', { month: formatMonth(summary.latestMonth) })}
                </Text>
              </Card>
            </SimpleGrid>

            <Card title={t('demand.salesByMonth')} description={t('demand.millionLitres')}>
              <LineChart
                {...chartProps}
                h={tokens.size.chart}
                data={sales.data.months}
                series={volumeSeries}
                valueFormatter={formatMillions}
                yAxisProps={{ domain: [0, 'auto'], width: tokens.plot.axisWidth }}
              />
            </Card>

            <Card title={t('demand.avgPumpPrice')} description={t('demand.avgPumpPriceDesc')}>
              <LineChart
                {...chartProps}
                h={tokens.size.chartSmall}
                data={sales.data.months}
                series={priceSeries}
                valueFormatter={formatPrice}
                yAxisProps={{ domain: ['auto', 'auto'], width: tokens.plot.axisWidth }}
              />
            </Card>

            <Card title={t('demand.counties')} description={t('demand.countiesDesc')}>
              <Tabs defaultValue="map" keepMounted={false}>
                <Tabs.List mb="md">
                  <Tabs.Tab value="map">{t('demand.tabMap')}</Tabs.Tab>
                  <Tabs.Tab value="table">{t('demand.tabTable')}</Tabs.Tab>
                </Tabs.List>

                <Tabs.Panel value="table">
                  <TabFade>
                    {/* The change columns appear from the sm breakpoint, so the litres fit on a phone without scrolling. */}
                    <Table.ScrollContainer minWidth={0}>
                      <Table
                        striped
                        highlightOnHover
                        horizontalSpacing="xs"
                        style={{ fontVariantNumeric: 'tabular-nums' }}
                      >
                        <Table.Thead>
                          <Table.Tr>
                            <Table.Th>{t('demand.county')}</Table.Th>
                            <Table.Th ta="right">{t('demand.petrol')}</Table.Th>
                            <Table.Th ta="right" visibleFrom="sm">
                              {t('common.change')}
                            </Table.Th>
                            <Table.Th ta="right">{t('demand.diesel')}</Table.Th>
                            <Table.Th ta="right" visibleFrom="sm">
                              {t('common.change')}
                            </Table.Th>
                          </Table.Tr>
                        </Table.Thead>
                        <Table.Tbody>
                          {sales.data.counties.map((row) => (
                            <Table.Tr key={row.county}>
                              <Table.Td>{t(`counties.${row.county}`, { defaultValue: row.county })}</Table.Td>
                              <Table.Td ta="right">
                                {formatMillions(row.petrolLitres)}
                                {row.petrolChangePct !== null && (
                                  <Text
                                    hiddenFrom="sm"
                                    size="xs"
                                    fw={700}
                                    c={row.petrolChangePct >= 0 ? 'positive.7' : 'danger.6'}
                                  >
                                    {`${row.petrolChangePct > 0 ? '+' : ''}${formatPercent(row.petrolChangePct)}`}
                                  </Text>
                                )}
                              </Table.Td>
                              <Table.Td ta="right" visibleFrom="sm">
                                {formatChange(row.petrolChangePct)}
                              </Table.Td>
                              <Table.Td ta="right">
                                {formatMillions(row.dieselLitres)}
                                {row.dieselChangePct !== null && (
                                  <Text
                                    hiddenFrom="sm"
                                    size="xs"
                                    fw={700}
                                    c={row.dieselChangePct >= 0 ? 'positive.7' : 'danger.6'}
                                  >
                                    {`${row.dieselChangePct > 0 ? '+' : ''}${formatPercent(row.dieselChangePct)}`}
                                  </Text>
                                )}
                              </Table.Td>
                              <Table.Td ta="right" visibleFrom="sm">
                                {formatChange(row.dieselChangePct)}
                              </Table.Td>
                            </Table.Tr>
                          ))}
                        </Table.Tbody>
                      </Table>
                    </Table.ScrollContainer>
                  </TabFade>
                </Tabs.Panel>

                <Tabs.Panel value="map">
                  <TabFade>
                    <Suspense
                      fallback={
                        <Center h={tokens.size.panel}>
                          <Loader size="sm" />
                        </Center>
                      }
                    >
                      <CountyMap counties={sales.data.counties} />
                    </Suspense>
                  </TabFade>
                </Tabs.Panel>
              </Tabs>
            </Card>

            <Card
              title={t('demand.forecastTitle')}
              description={t('demand.forecastDesc')}
              action={
                <SegmentedControl
                  size="xs"
                  value={forecastProduct}
                  onChange={(value) => setForecastProduct(value)}
                  data={[
                    { value: 'Euro95', label: t('products.Euro95') },
                    { value: 'Diesel', label: t('products.Diesel') },
                  ]}
                />
              }
            >
              <DemandForecast product={forecastProduct} />
            </Card>
          </Stack>
        )}
      </LoadingArea>
    </Stack>
  );
}

// Mantine's Transition starts in its final state, so a panel mounted with mounted=true never animates.
// The flag flips one effect later, which gives every tab switch a fade-in. The theme does not set
// respectReducedMotion, so this component checks the media query itself.
function TabFade({ children }: { children: ReactNode }) {
  const [mounted, setMounted] = useState(false);
  const reducedMotion = useReducedMotion();
  // The one place a synchronous setState in an effect is intended: it must run after the first paint.
  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setMounted(true);
  }, []);

  return (
    <Transition
      mounted={mounted}
      transition="fade"
      duration={reducedMotion ? 0 : tokens.motion.tabFadeMs}
      timingFunction="ease"
    >
      {(styles) => <div style={styles}>{children}</div>}
    </Transition>
  );
}

// Colour and arrow show the direction of the change; a missing value renders as a dash.
function formatChange(change: number | null) {
  if (change === null) return '—';
  const up = change >= 0;
  return (
    <Badge
      component="span"
      color={up ? 'positive' : 'danger'}
      variant="light"
      size="sm"
      leftSection={up ? '▲' : '▼'}
    >
      <AnimatedNumber value={change} format={(v: number) => `${v > 0 ? '+' : ''}${formatPercent(v)}`} />
    </Badge>
  );
}

function Total({ title, litres, change }: { title: string; litres: number; change: number | null }) {
  const { t } = useTranslation();
  return (
    <Card title={title}>
      <Text fz="stat" fw={800} lh="tight" c="navy.6">
        <AnimatedNumber value={litres} format={formatMillions} />{' '}
        <Text span size="sm" c="dimmed">
          {t('common.millionLitres')}
        </Text>
      </Text>
      <Text mt="xxs" size="xs" c="dimmed">
        {formatChange(change)} {t('common.vsLast12Months')}
      </Text>
    </Card>
  );
}
