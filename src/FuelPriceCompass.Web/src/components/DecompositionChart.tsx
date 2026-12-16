import { CompositeChart, type CompositeChartSeries } from '@mantine/charts';
import { useMediaQuery } from '@mantine/hooks';
import { useTranslation } from 'react-i18next';
import type { DecompositionPoint } from '@/api/types';
import { seriesColors } from '@/lib/colors';
import { formatPrice, formatWeek, formatWeekLong, labelText } from '@/lib/format';
import { tokens } from '@/lib/theme';

// Four stacked cost layers plus the retail line on top, so the sum of the areas is the pump price.
function buildSeries(t: (key: string) => string): CompositeChartSeries[] {
  return [
    { type: 'area', name: 'productCost', label: t('components.productCost'), color: seriesColors.crude },
    { type: 'area', name: 'excise', label: t('components.excise'), color: seriesColors.excise },
    { type: 'area', name: 'vat', label: t('components.vat'), color: seriesColors.vat },
    { type: 'area', name: 'impliedSpread', label: t('components.spread'), color: seriesColors.spread },
    { type: 'line', name: 'retail', label: t('components.retail'), color: seriesColors.retail },
  ];
}

// Recharts omits the label while the tooltip is inactive, so fall back to the raw value.
function formatTooltipWeek(label: unknown): string {
  const value = labelText(label);
  return /^\d{4}-\d{2}-\d{2}$/.test(value) ? formatWeekLong(value) : value;
}

export default function DecompositionChart({ points }: { points: DecompositionPoint[] }) {
  const { t } = useTranslation();
  const series = buildSeries(t);
  // Below the Mantine sm breakpoint the plot is only ~340 px wide: fewer date labels, a narrower
  // value axis, and room on the right so the last date label is not cut off.
  const compact = useMediaQuery('(max-width: 47.99em)');
  return (
    <CompositeChart
      h={tokens.size.chartLarge}
      data={points}
      dataKey="week"
      series={series}
      curveType="monotone"
      strokeWidth={tokens.plot.lineWidthBold}
      withDots
      dotProps={{
        r: tokens.plot.dotRadiusSmall,
        strokeWidth: tokens.plot.dotStrokeSmall,
        stroke: 'var(--mantine-color-white)',
      }}
      activeDotProps={{
        r: tokens.plot.activeDotRadius,
        strokeWidth: tokens.plot.activeDotStroke,
        stroke: 'var(--mantine-color-white)',
      }}
      withLegend
      gridAxis="y"
      tickLine="none"
      valueFormatter={formatPrice}
      areaProps={() => ({
        stackId: 'price',
        fillOpacity: tokens.plot.areaFillOpacity,
        strokeOpacity: 1,
      })}
      xAxisProps={{
        tickFormatter: formatWeek,
        minTickGap: compact ? tokens.plot.tickGapCompact : tokens.plot.tickGapWide,
        padding: { left: 0, right: tokens.plot.tickEdgePad },
      }}
      yAxisProps={{
        domain: [0, 'auto'],
        width: compact ? tokens.plot.axisWidthCompact : tokens.plot.axisWidthWide,
      }}
      tooltipProps={{ labelFormatter: formatTooltipWeek }}
      legendProps={{ verticalAlign: 'bottom' }}
    />
  );
}
