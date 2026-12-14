import { tokens } from '@/lib/theme';

// Chart series palette. The values live in lib/theme.ts (tokens.chart); this file only groups them.
export const seriesColors = {
  crude: tokens.chart.productCost,
  excise: tokens.chart.excise,
  vat: tokens.chart.vat,
  spread: tokens.chart.spread,
  retail: tokens.chart.retail,
} as const;

// One colour per fuel on the demand page; checked for colour-blind separation on white.
export const salesColors = {
  euro95: tokens.chart.euro95,
  euro98: tokens.chart.euro98,
  diesel: tokens.chart.diesel,
} as const;

// County choropleth on /demand, built from the theme's positive and danger palettes.
export const mapColors = {
  growthLight: tokens.map.growthLight,
  growthStrong: tokens.map.growthStrong,
  declineLight: tokens.map.declineLight,
  declineStrong: tokens.map.declineStrong,
  none: tokens.map.none,
  border: tokens.map.border,
  selectedBorder: tokens.map.selectedBorder,
  borderHover: tokens.map.borderHover,
} as const;
