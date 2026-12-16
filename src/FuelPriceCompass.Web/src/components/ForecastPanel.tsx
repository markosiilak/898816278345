import { Badge, Group, Stack, Table, Text } from '@mantine/core';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { FuelProduct } from '@/api/types';
import { useForecast, useRecommendation } from '@/api/queries';
import AdviceFeedback from '@/components/AdviceFeedback';
import { EmptyState, ErrorState, LoadingArea } from '@/components/States';
import { formatEuro, formatPrice, formatWeekLong } from '@/lib/format';
import { tokens } from '@/lib/theme';

// The recommendation endpoint also returns a saving for a tank of this size. The page shows only the
// per-litre figures, so the value just fills the request.
const TANK_LITRES = 50;

// Forecast for the next four weeks plus the price signal ("drop likely" / "no drop forecast") derived from it.
export default function ForecastPanel({ product }: { product: FuelProduct }) {
  const { t } = useTranslation();
  const forecast = useForecast(product);
  const recommendation = useRecommendation(product, TANK_LITRES);

  const hasHistory = (forecast.data?.metrics.backtestWeeks ?? 0) > 0;

  return (
    <LoadingArea
      visible={forecast.isPending || recommendation.isPending}
      minHeight={tokens.size.loading.forecast}
    >
      {forecast.isError && (
        <ErrorState message={forecast.error.message} onRetry={() => void forecast.refetch()} />
      )}

      {forecast.data && !hasHistory && <EmptyState message={t('errors.forecastTooLittle')} />}

      {forecast.data && hasHistory && (
        <Stack gap="md">
          {recommendation.data && (
            <Group gap="sm" wrap="wrap">
              <Badge
                size="lg"
                radius="sm"
                variant="light"
                color={recommendation.data.action === 'wait' ? 'positive' : 'navy'}
              >
                {recommendation.data.action === 'wait' ? t('forecast.wait') : t('forecast.fillNow')}
              </Badge>
              <Text size="sm">{recommendationText(recommendation.data, t)}</Text>
              <AdviceFeedback
                product={product}
                action={recommendation.data.action === 'wait' ? 'wait' : 'fill-now'}
              />
            </Group>
          )}

          <Table striped withTableBorder highlightOnHover>
            <Table.Thead>
              <Table.Tr>
                <Table.Th>{t('common.week')}</Table.Th>
                <Table.Th ta="right">{t('common.forecast')}</Table.Th>
                <Table.Th ta="right">{t('common.interval80')}</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {forecast.data.points.map((point) => (
                <Table.Tr key={point.week}>
                  <Table.Td>{formatWeekLong(point.week)}</Table.Td>
                  <Table.Td ta="right" fw={600} style={{ fontVariantNumeric: 'tabular-nums' }}>
                    {formatPrice(point.point)} €/l
                  </Table.Td>
                  <Table.Td ta="right" c="dimmed" style={{ fontVariantNumeric: 'tabular-nums' }}>
                    {formatPrice(point.lower80)} – {formatPrice(point.upper80)} €/l
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>

          <Text size="xs" c="dimmed">
            {forecast.data.metrics.model.startsWith('Naiivne')
              ? t('forecast.naiveNote', {
                  naiveMae: formatPrice(forecast.data.metrics.naiveMae),
                  naiveMape: formatPrice(forecast.data.metrics.naiveMape),
                  mae: formatPrice(forecast.data.metrics.mae),
                  mape: formatPrice(forecast.data.metrics.mape),
                })
              : t('forecast.modelNote', {
                  model: modelLabel(forecast.data.metrics.model, t),
                  mae: formatPrice(forecast.data.metrics.mae),
                  naiveMae: formatPrice(forecast.data.metrics.naiveMae),
                  mape: formatPrice(forecast.data.metrics.mape),
                  naiveMape: formatPrice(forecast.data.metrics.naiveMape),
                })}{' '}
            · {t('forecast.backtestWeeks', { count: forecast.data.metrics.backtestWeeks })}
            {forecast.data.metrics.windows > 0 && (
              <>
                {' '}
                ·{' '}
                {t('forecast.windows', {
                  won: forecast.data.metrics.windowsWon,
                  total: forecast.data.metrics.windows,
                })}
              </>
            )}
          </Text>
        </Stack>
      )}
    </LoadingArea>
  );
}

type TranslateFn = TFunction;

function modelLabel(model: string, t: TranslateFn): string {
  if (model.startsWith('Naiivne')) return t('forecast.modelNaive');
  if (model.startsWith('ML.NET')) return t('forecast.modelTree');
  if (model.startsWith('Andmeid')) return t('forecast.modelNoHistory');
  return model;
}

function recommendationText(
  data: { rationaleCode?: string; rationaleParams?: Record<string, number> | null; rationale: string },
  t: TranslateFn,
): string {
  const code = data.rationaleCode;
  if (!code) return data.rationale;
  const params = data.rationaleParams ?? {};
  const formatted: Record<string, string> = {};
  for (const [key, value] of Object.entries(params)) {
    if (key === 'tank' || key === 'weeks' || key === 'calls' || key === 'fell') {
      formatted[key] = String(Math.round(value));
    } else if (key === 'savingPerLitre') {
      formatted[key] = formatPrice(value / 100);
    } else if (key === 'saving') {
      formatted[key] = formatEuro(value);
    } else {
      formatted[key] = formatPrice(value);
    }
  }
  return t(`rationale.${code}`, formatted);
}
