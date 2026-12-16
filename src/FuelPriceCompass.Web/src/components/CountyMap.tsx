import { useEffect, useMemo, useState } from 'react';
import { useLocalStorage } from '@mantine/hooks';
import { Alert, Box, Grid, Group, SegmentedControl, Text } from '@mantine/core';
import { useTranslation } from 'react-i18next';
import type { CountySalesSummary } from '@/api/types';
import AnimatedNumber from '@/components/AnimatedNumber';
import AnimatedReveal from '@/components/AnimatedReveal';
import { mapColors } from '@/lib/colors';
import { formatMillions, formatPercent } from '@/lib/format';
import { tokens } from '@/lib/theme';

type Metric = 'petrol' | 'diesel';
type CountyFeatureCollection = GeoJSON.FeatureCollection<
  GeoJSON.Polygon | GeoJSON.MultiPolygon,
  { shapeName?: string }
>;

// The file is rounded to four decimals (about 11 m) and written without whitespace: 410 kB -> 200 kB, and the
// map looks the same. It is cached for a day, so a changed file needs a new name to reach readers sooner.
const GEOJSON_URL = `${import.meta.env.BASE_URL}estonia-counties.geojson`;
// Estonia lies around 59 °N. Scaling longitude by cos(latitude) keeps the shapes undistorted.
const LON_SCALE = Math.cos((59 * Math.PI) / 180);
const VIEW_PADDING = 0.05;

// The API names counties "Harjumaa", the boundary file "Harju maakond".
function boundaryName(county: string): string {
  return `${county.replace(/maa$/, '')} maakond`;
}

const SELECTED_STORAGE_KEY = 'fpc.demand.county';
const DEFAULT_COUNTY = boundaryName('Harjumaa');

// Anything that is not a county name (junk in storage, a hand-edited key) falls back to the default.
const isCountyName = (value: string | undefined): value is string =>
  value !== undefined && value.endsWith(' maakond');

function parseHex(hex: string): [number, number, number] {
  const value = parseInt(hex.slice(1), 16);
  return [(value >> 16) & 255, (value >> 8) & 255, value & 255];
}

function mixColor(from: string, to: string, t: number): string {
  const [r1, g1, b1] = parseHex(from);
  const [r2, g2, b2] = parseHex(to);
  const channel = (a: number, b: number) => Math.round(a + (b - a) * t);
  return `rgb(${channel(r1, r2)}, ${channel(g1, g2)}, ${channel(b1, b2)})`;
}

function changeColor(change: number | null, maxAbs: number): string {
  if (change === null || !Number.isFinite(change)) return mapColors.none;
  const t = maxAbs > 0 ? Math.min(1, Math.abs(change) / maxAbs) : 1;
  return change >= 0
    ? mixColor(mapColors.growthLight, mapColors.growthStrong, t)
    : mixColor(mapColors.declineLight, mapColors.declineStrong, t);
}

function metricChange(county: CountySalesSummary, metric: Metric): number | null {
  return metric === 'petrol' ? county.petrolChangePct : county.dieselChangePct;
}

function rings(geometry: GeoJSON.Polygon | GeoJSON.MultiPolygon): GeoJSON.Position[][] {
  return geometry.type === 'Polygon' ? geometry.coordinates : geometry.coordinates.flat();
}

interface Projected {
  viewBox: string;
  // width / height of the drawing, so the box can follow it instead of leaving empty bands.
  aspect: number;
  shapes: { name: string; d: string }[];
}

// Equirectangular projection with the longitude scaled, fitted to the whole country.
function project(collection: CountyFeatureCollection): Projected {
  const positions = collection.features.flatMap((feature) => rings(feature.geometry).flat());
  // A GeoJSON position is [lon, lat, ...]. A missing value becomes NaN, so a malformed file breaks the
  // drawing visibly instead of silently drawing at 0.
  const minLon = Math.min(...positions.map(([lon = NaN]) => lon));
  const maxLon = Math.max(...positions.map(([lon = NaN]) => lon));
  const minLat = Math.min(...positions.map(([, lat = NaN]) => lat));
  const maxLat = Math.max(...positions.map(([, lat = NaN]) => lat));

  const toXY = ([lon = NaN, lat = NaN]: GeoJSON.Position): [number, number] => [
    (lon - minLon) * LON_SCALE,
    maxLat - lat,
  ];
  const width = (maxLon - minLon) * LON_SCALE;
  const height = maxLat - minLat;
  const pad = Math.max(width, height) * VIEW_PADDING;

  const shapes = collection.features.map((feature) => {
    const d = rings(feature.geometry)
      .map(
        (ring) =>
          ring
            .map((position, index) => {
              const [x, y] = toXY(position);
              return `${index === 0 ? 'M' : 'L'}${x.toFixed(4)} ${y.toFixed(4)}`;
            })
            .join('') + 'Z',
      )
      .join('');
    return { name: String(feature.properties?.shapeName ?? ''), d };
  });

  return {
    viewBox: `${-pad} ${-pad} ${width + 2 * pad} ${height + 2 * pad}`,
    aspect: (width + 2 * pad) / (height + 2 * pad),
    shapes,
  };
}

export default function CountyMap({ counties }: { counties: CountySalesSummary[] }) {
  const { t } = useTranslation();
  const [metric, setMetric] = useState<Metric>('petrol');
  const [geo, setGeo] = useState<CountyFeatureCollection | null>(null);
  const [failed, setFailed] = useState(false);
  // The county the reader clicked (or activated with the keyboard). It drives the outline and the panel,
  // starts as Harjumaa and is remembered in localStorage across visits (same hook as the Prices page).
  const [selected, setSelected] = useLocalStorage<string>({
    key: SELECTED_STORAGE_KEY,
    defaultValue: DEFAULT_COUNTY,
    getInitialValueInEffect: false,
    serialize: (value) => value,
    deserialize: (value) => (isCountyName(value) ? value : DEFAULT_COUNTY),
  });

  useEffect(() => {
    let cancelled = false;
    fetch(GEOJSON_URL)
      .then((response) => {
        if (!response.ok) throw new Error(`GeoJSON ${response.status}`);
        return response.json() as Promise<CountyFeatureCollection>;
      })
      .then((data) => {
        if (!cancelled) setGeo(data);
      })
      .catch(() => {
        if (!cancelled) setFailed(true);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const projected = useMemo(() => (geo ? project(geo) : null), [geo]);

  const byBoundary = useMemo(
    () => new Map(counties.map((county) => [boundaryName(county.county), county])),
    [counties],
  );

  // One scale for the whole map, so the colours and the legend agree.
  const maxAbs = useMemo(
    () => Math.max(1, ...counties.map((county) => Math.abs(metricChange(county, metric) ?? 0))),
    [counties, metric],
  );

  const shownCounty = byBoundary.get(selected);

  if (failed) {
    return (
      <Alert color="gray" title={t('map.title')}>
        {t('map.dataMissing')}
      </Alert>
    );
  }

  const legendLabel = metric === 'petrol' ? t('demand.petrol') : t('demand.diesel');

  return (
    <Box>
      <Group justify="space-between" align="center" mb="xs" wrap="wrap">
        <Text size="sm" c="dimmed">
          {t('map.hint')}
        </Text>
        <SegmentedControl
          size="xs"
          value={metric}
          onChange={(value) => setMetric(value)}
          data={[
            { value: 'petrol', label: t('demand.petrol') },
            { value: 'diesel', label: t('demand.diesel') },
          ]}
        />
      </Group>

      <Grid gap="md">
        {/* Info panel: one third of the width, on the left of the map. */}
        <Grid.Col span={{ base: 12, sm: 4 }} order={{ base: 2, sm: 1 }}>
          <Box
            h="100%"
            mih={{ base: 0, sm: tokens.size.panel }}
            p="md"
            style={{
              background: 'var(--mantine-color-white)',
              borderRadius: 'var(--mantine-radius-md)',
              border: `${tokens.size.hairline}px solid var(--mantine-color-gray-2)`,
              boxShadow: 'var(--mantine-shadow-sm)',
              borderLeft: `${tokens.size.accentBar}px solid ${
                shownCounty ? changeColor(metricChange(shownCounty, metric), maxAbs) : mapColors.none
              }`,
            }}
          >
            {shownCounty && (
              <>
                {/* Only the county name re-enters on a change. The figures below stay mounted, so they count
                    from their previous value instead of restarting from zero. */}
                <AnimatedReveal trigger={shownCounty.county} duration={tokens.motion.revealFastMs}>
                  <Text fz="figure" fw={800} lh="snug" c="navy.6">
                    {t(`counties.${shownCounty.county}`, { defaultValue: shownCounty.county })}
                  </Text>
                </AnimatedReveal>
                <Text
                  size="xs"
                  c="dimmed"
                  fw={600}
                  tt="uppercase"
                  mt="xxs"
                  style={{ letterSpacing: tokens.tracking.caps }}
                >
                  {`${legendLabel} · ${t('common.vsLast12Months')}`}
                </Text>

                <Box mt="md">
                  {(
                    [
                      [t('demand.petrol'), shownCounty.petrolLitres, shownCounty.petrolChangePct],
                      [t('demand.diesel'), shownCounty.dieselLitres, shownCounty.dieselChangePct],
                    ] as const
                  ).map(([label, litres, change]) => (
                    <Box
                      key={label}
                      py="sm"
                      style={{ borderTop: `${tokens.size.hairline}px solid var(--mantine-color-gray-2)` }}
                    >
                      <Text
                        size="xs"
                        c="dimmed"
                        fw={600}
                        tt="uppercase"
                        style={{ letterSpacing: tokens.tracking.captions }}
                      >
                        {label}
                      </Text>
                      <Group justify="space-between" align="baseline" wrap="nowrap" mt="xxs">
                        <Text fz="xl" fw={700} style={{ fontVariantNumeric: 'tabular-nums' }}>
                          <AnimatedNumber value={litres} format={formatMillions} />{' '}
                          {t('common.millionLitres')}
                        </Text>
                        {change !== null && (
                          <Text
                            fz="lg"
                            fw={800}
                            c={change > 0 ? 'positive.7' : change < 0 ? 'danger.6' : 'dimmed'}
                            style={{ fontVariantNumeric: 'tabular-nums' }}
                          >
                            <AnimatedNumber
                              value={change}
                              format={(v: number) => `${v > 0 ? '+' : ''}${formatPercent(v)}`}
                            />
                          </Text>
                        )}
                      </Group>
                    </Box>
                  ))}
                </Box>
              </>
            )}
          </Box>
        </Grid.Col>

        {/* Map: two thirds of the width, on the right. */}
        <Grid.Col span={{ base: 12, sm: 8 }} order={{ base: 1, sm: 2 }}>
          <Box
            pos="relative"
            mah={tokens.size.panel}
            mih={projected ? undefined : tokens.size.chartSmall}
            className="fpc-county-map"
            data-ready={projected ? 'true' : 'false'}
            style={{
              borderRadius: 'var(--mantine-radius-md)',
              overflow: 'hidden',
              aspectRatio: projected ? String(projected.aspect) : undefined,
            }}
          >
            {projected && (
              <svg
                viewBox={projected.viewBox}
                role="img"
                aria-label={`${t('map.title')}: ${legendLabel}`}
                preserveAspectRatio="xMidYMid meet"
                style={{ width: '100%', height: '100%', display: 'block' }}
              >
                {projected.shapes.map((shape) => {
                  const county = byBoundary.get(shape.name);
                  const change = county ? metricChange(county, metric) : null;
                  const isSelected = selected === shape.name;
                  const select = () => {
                    if (county) setSelected(shape.name);
                  };
                  return (
                    <path
                      key={shape.name}
                      d={shape.d}
                      role={county ? 'button' : undefined}
                      tabIndex={county ? 0 : undefined}
                      aria-pressed={county ? isSelected : undefined}
                      aria-label={
                        county ? t(`counties.${county.county}`, { defaultValue: county.county }) : undefined
                      }
                      fill={changeColor(change, maxAbs)}
                      fillOpacity={isSelected ? tokens.map.selectedFillOpacity : tokens.map.fillOpacity}
                      stroke={isSelected ? mapColors.selectedBorder : mapColors.border}
                      strokeWidth={isSelected ? tokens.map.selectedStrokeWidth : tokens.map.strokeWidth}
                      vectorEffect="non-scaling-stroke"
                      style={{
                        cursor: county ? 'pointer' : 'default',
                        outline: 'none',
                        transition: tokens.map.transition,
                      }}
                      onClick={select}
                      onKeyDown={(event) => {
                        if (event.key === 'Enter' || event.key === ' ') {
                          event.preventDefault();
                          select();
                        }
                      }}
                    />
                  );
                })}
              </svg>
            )}
          </Box>

          <Group justify="space-between" mt="xs" gap="xs">
            <Text size="xs" c="dimmed">
              {t('map.legend', { label: legendLabel })}
            </Text>
            <Group gap="xs">
              <Text size="xs" c="dimmed">
                −{formatPercent(maxAbs)}
              </Text>
              <Box
                w={tokens.size.legendBar}
                h={tokens.size.dotSmall}
                style={{
                  borderRadius: 'var(--mantine-radius-sm)',
                  background: `linear-gradient(90deg, ${mapColors.declineStrong}, ${mapColors.declineLight}, ${mapColors.none}, ${mapColors.growthLight}, ${mapColors.growthStrong})`,
                }}
              />
              <Text size="xs" c="dimmed">
                +{formatPercent(maxAbs)}
              </Text>
            </Group>
          </Group>
        </Grid.Col>
      </Grid>
    </Box>
  );
}
