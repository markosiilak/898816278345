import { Badge, Box, Group, Text, Timeline } from '@mantine/core';
import { useTranslation } from 'react-i18next';
import type { DecompositionPoint } from '@/api/types';
import AnimatedNumber from '@/components/AnimatedNumber';
import AnimatedReveal from '@/components/AnimatedReveal';
import { seriesColors } from '@/lib/colors';
import { formatDelta, formatPrice, formatWeekLong } from '@/lib/format';
import { tokens } from '@/lib/theme';

const components = [
  { key: 'productCost', labelKey: 'components.productCost', color: seriesColors.crude },
  { key: 'excise', labelKey: 'components.excise', color: seriesColors.excise },
  { key: 'vat', labelKey: 'components.vat', color: seriesColors.vat },
  { key: 'impliedSpread', labelKey: 'components.spread', color: seriesColors.spread },
] as const;

interface PriceTimelineProps {
  /** Newest first, as delivered by the paged feed. */
  points: DecompositionPoint[];
}

export default function PriceTimeline({ points }: PriceTimelineProps) {
  const { t } = useTranslation();
  return (
    <Timeline bulletSize={tokens.size.timelineBullet} lineWidth={tokens.size.timelineLine} color="navy">
      {points.map((row, index) => {
        // Rows are newest first, so the next row is the week the change is measured against.
        const previous = points[index + 1];
        const delta = previous ? row.retail - previous.retail : undefined;

        return (
          <Timeline.Item
            key={row.week}
            title={
              <Text size="sm" fw={600} c="navy.6">
                {formatWeekLong(row.week)}
              </Text>
            }
            bullet={
              <Box
                w={tokens.size.dot}
                h={tokens.size.dot}
                style={{
                  borderRadius: '50%',
                  background:
                    delta === undefined
                      ? 'var(--mantine-color-navy-6)'
                      : delta > 0
                        ? 'var(--mantine-color-danger-6)'
                        : delta < 0
                          ? 'var(--mantine-color-positive-6)'
                          : 'var(--mantine-color-gray-5)',
                }}
              />
            }
          >
            <AnimatedReveal trigger={row.week} duration={tokens.motion.revealFastMs}>
              <Group align="baseline" gap="sm" mt="xxs">
                <Text fz="figure" fw={800} lh="tight">
                  <AnimatedNumber
                    value={row.retail}
                    format={formatPrice}
                    duration={tokens.motion.countUpFastMs}
                  />
                </Text>
                <Text size="sm" c="dimmed">
                  €/l
                </Text>
                {delta !== undefined && (
                  <Badge
                    color={delta > 0 ? 'danger' : delta < 0 ? 'positive' : 'gray'}
                    variant="light"
                    radius="sm"
                    tt="none"
                  >
                    {formatDelta(delta)}
                  </Badge>
                )}
              </Group>

              <Group gap="md" mt="xxs" wrap="wrap">
                {components.map((component) => (
                  <Group key={component.key} gap="xxs" wrap="nowrap">
                    <Box
                      w={tokens.size.dotSmall}
                      h={tokens.size.dotSmall}
                      style={{ borderRadius: '50%', background: component.color }}
                    />
                    <Text size="xs" c="dimmed">
                      {t(component.labelKey)}
                    </Text>
                    <Text size="xs" fw={600} style={{ fontVariantNumeric: 'tabular-nums' }}>
                      {formatPrice(row[component.key])}
                    </Text>
                  </Group>
                ))}
              </Group>
            </AnimatedReveal>
          </Timeline.Item>
        );
      })}
    </Timeline>
  );
}
