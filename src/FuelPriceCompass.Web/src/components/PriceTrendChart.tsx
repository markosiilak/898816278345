import { LineChart } from '@mantine/charts';
import { Box, VisuallyHidden } from '@mantine/core';
import { useTranslation } from 'react-i18next';
import type { PricePoint } from '@/api/types';
import { seriesColors } from '@/lib/colors';
import { formatPrice, formatWeek, formatWeekLong, labelText } from '@/lib/format';
import { tokens } from '@/lib/theme';

// Recharts calls the label formatter with whatever the axis currently holds - and with an empty value
// while the tooltip is inactive - so anything that is not an ISO date is passed through unchanged.
function formatTooltipWeek(label: unknown): string {
  const value = labelText(label);
  return /^\d{4}-\d{2}-\d{2}$/.test(value) ? formatWeekLong(value) : value;
}

// Retail price trend for the landing page. Mantine Charts renders through Recharts, which is ~200 kB
// gzipped, so this component is loaded lazily (see HomePage) and never blocks the first paint.
export default function PriceTrendChart({ points }: { points: PricePoint[] }) {
  const { t } = useTranslation();
  const firstPoint = points[0];
  const lastPoint = points[points.length - 1];
  if (!firstPoint || !lastPoint) return null;

  const data = points.map((point) => ({ week: point.week, price: point.eurPerLitre }));
  const first = firstPoint.week;
  const last = lastPoint.week;
  const latest = lastPoint.eurPerLitre;

  return (
    <Box>
      <LineChart
        h={tokens.size.chartSmall}
        data={data}
        dataKey="week"
        series={[{ name: 'price', label: t('components.retail'), color: seriesColors.crude }]}
        curveType="monotone"
        strokeWidth={tokens.plot.lineWidthBold}
        withDots
        dotProps={{
          r: tokens.plot.dotRadiusSmall,
          strokeWidth: tokens.plot.dotStrokeSmall,
          stroke: 'var(--mantine-color-white)',
        }}
        activeDotProps={{
          r: tokens.plot.activeDotRadiusSmall,
          strokeWidth: tokens.plot.activeDotStroke,
          stroke: 'var(--mantine-color-white)',
        }}
        gridAxis="y"
        tickLine="none"
        valueFormatter={formatPrice}
        xAxisProps={{ tickFormatter: formatWeek, minTickGap: tokens.plot.tickGapWide }}
        yAxisProps={{ domain: ['auto', 'auto'], width: tokens.plot.axisWidthWide }}
        tooltipProps={{ labelFormatter: formatTooltipWeek }}
      />

      {/* Recharts output is not screen-reader friendly on its own; the trend is stated in words too. */}
      <VisuallyHidden>
        {t('home.trendA11y', {
          from: formatWeekLong(first),
          to: formatWeekLong(last),
          price: formatPrice(latest),
        })}
      </VisuallyHidden>
    </Box>
  );
}
