import { Table, Text } from '@mantine/core';
import { useTranslation } from 'react-i18next';
import { useDemandForecast } from '@/api/queries';
import { EmptyState, ErrorState, LoadingArea } from '@/components/States';
import { formatMillions, formatMonth, formatPercent } from '@/lib/format';
import { tokens } from '@/lib/theme';

export type Product = 'Euro95' | 'Diesel';

interface DemandForecastProps {
  product: Product;
}

// Next six months of national litres sold, per product. The table says which predictor is served and
// how it did against the same-month-last-year baseline on the latest 12-month window.
export default function DemandForecast({ product }: DemandForecastProps) {
  const { t } = useTranslation();
  const forecast = useDemandForecast(product);
  const data = forecast.data;

  return (
    <LoadingArea visible={forecast.isPending} minHeight={tokens.size.loading.demandForecast}>
      {forecast.isError && (
        <ErrorState message={forecast.error.message} onRetry={() => void forecast.refetch()} />
      )}
      {data?.modelCode === 'no-history' && <EmptyState message={t('demand.forecastNoHistory')} />}
      {data && data.modelCode !== 'no-history' && (
        <>
          <Table striped withTableBorder highlightOnHover mt="xs">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>{t('demand.forecastMonth')}</Table.Th>
                <Table.Th ta="right">{`${t('demand.forecastLitres')}, ${t('common.millionLitres')}`}</Table.Th>
                <Table.Th ta="right">{t('common.interval80')}</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {data.points.map((point) => (
                <Table.Tr key={point.month}>
                  <Table.Td style={{ whiteSpace: 'nowrap' }}>{formatMonth(point.month)}</Table.Td>
                  <Table.Td
                    ta="right"
                    fw={600}
                    style={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}
                  >
                    {formatMillions(point.litres)}
                  </Table.Td>
                  <Table.Td
                    ta="right"
                    c="dimmed"
                    style={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}
                  >
                    {formatMillions(point.lower80)} – {formatMillions(point.upper80)}
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
          <Text size="xs" c="dimmed" mt="xs">
            {data.modelCode === 'tree'
              ? t('demand.forecastTree', { mape: formatPercent(data.mape) })
              : t('demand.forecastNaive', { mape: formatPercent(data.naiveMape) })}
            {' · '}
            {t('demand.forecastWindows', { won: data.windowsWon, total: data.windows })}
          </Text>
        </>
      )}
    </LoadingArea>
  );
}
