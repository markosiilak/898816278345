import { LineChart } from '@mantine/charts';
import { Anchor, Badge, Group, SimpleGrid, Stack, Text, Title } from '@mantine/core';
import { useTranslation } from 'react-i18next';
import { useElectricity } from '@/api/queries';
import Card from '@/components/Card';
import { EmptyState, ErrorState, LoadingArea } from '@/components/States';
import {
  PACKAGES,
  PACKAGES_SOURCE,
  SNAPSHOT_DATE,
  cheapestFixedDay,
  summarizeMarket,
} from '@/data/electricity';
import type { ElectricityPackage, PackageKind } from '@/data/electricity';
import { seriesColors } from '@/lib/colors';
import { formatCents, formatEuro, formatMonth, formatWeek, labelText } from '@/lib/format';
import { tokens } from '@/lib/theme';

const KIND_COLOR: Record<PackageKind, string> = {
  fixed: 'navy',
  exchange: 'brand',
  capped: 'gray',
};

const MARKET_MONTHS = 16;

function PriceRow({ label, value }: { label: string; value: string }) {
  return (
    <Group justify="space-between" wrap="nowrap" gap="xs">
      <Text size="sm" c="dimmed">
        {label}
      </Text>
      <Text size="sm" fw={600} ta="right">
        {value}
      </Text>
    </Group>
  );
}

function PackageCard({ pkg }: { pkg: ElectricityPackage }) {
  const { t } = useTranslation();
  const unit = t('electricity.unit');
  return (
    <Card>
      <Stack gap="sm" h="100%">
        <Stack gap="xxs">
          <Badge color={KIND_COLOR[pkg.kind]} variant="light" radius="sm" w="fit-content">
            {t(`electricity.kind.${pkg.kind}`)}
          </Badge>
          <Title order={3} size="h5">
            {t(`electricity.names.${pkg.id}`)}
          </Title>
        </Stack>

        <Stack gap="xxs">
          {pkg.dayPrice !== undefined && (
            <PriceRow label={t('electricity.dayPrice')} value={`${formatCents(pkg.dayPrice)} ${unit}`} />
          )}
          {pkg.nightPrice !== undefined && (
            <PriceRow label={t('electricity.nightPrice')} value={`${formatCents(pkg.nightPrice)} ${unit}`} />
          )}
          {pkg.baseRate !== undefined && (
            <PriceRow label={t('electricity.baseRate')} value={`${formatCents(pkg.baseRate)} ${unit}`} />
          )}
          {pkg.marginal !== undefined && (
            <PriceRow label={t('electricity.marginal')} value={`${formatCents(pkg.marginal)} ${unit}`} />
          )}
          {pkg.includedKwh !== undefined && (
            <PriceRow label={t('electricity.includedKwh')} value={`${pkg.includedKwh} kWh`} />
          )}
          {pkg.overPrice !== undefined && (
            <PriceRow label={t('electricity.overPrice')} value={`${formatCents(pkg.overPrice)} ${unit}`} />
          )}
          <PriceRow label={t('electricity.monthlyFee')} value={formatEuro(pkg.monthlyFee)} />
        </Stack>

        <Anchor
          mt="auto"
          href={`https://www.alexela.ee${pkg.path}`}
          target="_blank"
          rel="noreferrer"
          size="sm"
          fw={600}
          c="navy.6"
        >
          {t('electricity.details')}
        </Anchor>
      </Stack>
    </Card>
  );
}

export default function ElectricityPage() {
  const { t } = useTranslation();
  const market = useElectricity(MARKET_MONTHS);
  const months = market.data?.months ?? [];
  const summary = summarizeMarket(months);
  const cheapest = cheapestFixedDay(PACKAGES);
  const marketUnit = t('electricity.marketUnit');

  return (
    <Stack gap="sm">
      <div>
        <Title order={1} fz={{ base: 'title', sm: 'stat' }}>
          {t('electricity.title')}
        </Title>
        <Text mt="xxs" size="sm" c="dimmed">
          {t('electricity.subtitle')}
        </Text>
        <Text mt="xxs" size="xs" c="dimmed">
          {t('electricity.snapshot', { date: formatWeek(SNAPSHOT_DATE) })}
        </Text>
      </div>

      <LoadingArea visible={market.isPending} minHeight={tokens.size.loading.page}>
        {market.isError && (
          <ErrorState message={market.error.message} onRetry={() => void market.refetch()} />
        )}
        {market.isSuccess && !summary && <EmptyState message={t('electricity.noMarketData')} />}

        {summary && (
          <Stack gap="sm">
            <SimpleGrid cols={{ base: 1, sm: 3 }} spacing="sm">
              <Card title={t('electricity.latestMonth')}>
                <Text fz="stat" fw={800} lh="tight" c="navy.6">
                  {formatCents(summary.latestAverage)}
                </Text>
                <Text mt="xxs" size="xs" c="dimmed">
                  {t('electricity.latestMonthDesc', { month: formatMonth(summary.latestMonth) })}
                </Text>
              </Card>
              <Card title={t('electricity.avg12m')}>
                <Text fz="stat" fw={800} lh="tight" c="navy.6">
                  {formatCents(summary.average12m)}
                </Text>
                <Text mt="xxs" size="xs" c="dimmed">
                  {t('electricity.avg12mDesc')}
                </Text>
              </Card>
              {cheapest && (
                <Card title={t('electricity.cheapestFixed')}>
                  <Text fz="stat" fw={800} lh="tight" c="navy.6">
                    {formatCents(cheapest.dayPrice ?? 0)}{' '}
                    <Text span size="sm" c="dimmed">
                      {t('electricity.unit')}
                    </Text>
                  </Text>
                  <Text mt="xxs" size="xs" c="dimmed">
                    {t('electricity.cheapestFixedDesc', {
                      name: t(`electricity.names.${cheapest.id}`),
                      fee: formatCents(cheapest.monthlyFee),
                    })}
                  </Text>
                </Card>
              )}
            </SimpleGrid>

            <Card title={t('electricity.marketChart')} description={t('electricity.marketChartDesc')}>
              <LineChart
                h={tokens.size.chart}
                data={months}
                dataKey="month"
                series={[
                  {
                    name: 'averageCentsPerKwh',
                    label: t('electricity.series.average'),
                    color: seriesColors.crude,
                  },
                ]}
                curveType="monotone"
                strokeWidth={tokens.plot.lineWidth}
                withDots
                dotProps={{
                  r: tokens.plot.dotRadius,
                  strokeWidth: tokens.plot.dotStroke,
                  fill: 'var(--mantine-color-white)',
                }}
                withLegend
                gridAxis="y"
                tickLine="none"
                valueFormatter={formatCents}
                xAxisProps={{ tickFormatter: formatMonth, minTickGap: tokens.plot.tickGap }}
                yAxisProps={{ domain: [0, 'auto'], width: tokens.plot.axisWidth }}
                tooltipProps={{
                  labelFormatter: (label: unknown) =>
                    /^\d{4}-/.test(labelText(label)) ? formatMonth(labelText(label)) : labelText(label),
                }}
                legendProps={{ verticalAlign: 'bottom' }}
              />
              <Text mt="xs" size="xs" c="dimmed">
                {marketUnit}
              </Text>
            </Card>
          </Stack>
        )}
      </LoadingArea>

      <div>
        <Title order={2} size="h4">
          {t('electricity.packagesTitle')}
        </Title>
        <Text mt="xxs" size="sm" c="dimmed">
          {t('electricity.packagesDesc')}
        </Text>
      </div>

      <SimpleGrid cols={{ base: 1, sm: 2, lg: 3 }} spacing="sm">
        {PACKAGES.map((pkg) => (
          <PackageCard key={pkg.id} pkg={pkg} />
        ))}
      </SimpleGrid>

      <Text size="xs" c="dimmed">
        {t('electricity.note')}{' '}
        <Anchor href={PACKAGES_SOURCE} target="_blank" rel="noreferrer" size="xs" c="dimmed">
          alexela.ee
        </Anchor>
      </Text>
    </Stack>
  );
}
