import { colorsTuple, createTheme, type CSSVariablesResolver } from '@mantine/core';

// Single source of design tokens for the whole web app.
//  - Mantine components read `theme` (colours, spacing, font sizes, radius, shadows).
//  - Plain TypeScript (charts, the county map, fixed sizes, motion) imports `tokens`.
//  - SCSS reads the `--fpc-*` variables that `cssVariablesResolver` writes onto :root.
// Do not hard-code colours, sizes or durations anywhere else.
//
// Why one file: the palette used to be copied by hand into lib/colors.ts, styles/index.scss and the header and
// map code, and some components used Mantine's default `teal`, `red` and `yellow`, which do not match the
// Alexela palette; use `positive`, `danger` and `gray` instead. A test that compared the copies would catch drift
// but not remove it, and generating the SCSS at build time is not needed because the resolver already gives
// SCSS the same values. Components and SCSS contain no hex, `rgba()` or literal px/ms values; the one exception
// is the 1 px sentinel element in `PricesPage`. Spacing that did not fit the scale was moved to the nearest
// step (2, 4 and 6 px became `xxs` = 4 px, 40 px became `xxl`).

// Palette lifted from alexela.ee theme tokens: primary #172057, CTA cyan #40d5ff,
// body text #1d2939, supporting green #30ce6f and red #ff507a.
export const palette = {
  white: '#ffffff',
  black: '#1d2939',
  navy: colorsTuple([
    '#eef0f8',
    '#d9ddec',
    '#b9c0d8',
    '#969fbf',
    '#737ea5',
    '#2f3d72',
    '#172057',
    '#131b4a',
    '#0f163c',
    '#0a102e',
  ]),
  brand: colorsTuple([
    '#eafcff',
    '#d0f7ff',
    '#abf0ff',
    '#86e8ff',
    '#63e0ff',
    '#52dbff',
    '#40d5ff',
    '#33bde8',
    '#249fc7',
    '#1382a5',
  ]),
  positive: colorsTuple([
    '#e9fbef',
    '#cdf5da',
    '#a3ebbf',
    '#75e0a0',
    '#4dd786',
    '#38d277',
    '#30ce6f',
    '#24b45f',
    '#1a974e',
    '#0d7a3d',
  ]),
  danger: colorsTuple([
    '#ffe9ef',
    '#ffd3de',
    '#ffb0c4',
    '#ff8ba6',
    '#ff6b8d',
    '#ff5c83',
    '#ff507a',
    '#e83f67',
    '#c92f53',
    '#a81f3f',
  ]),
  // Mantine's default grey, pinned here so every grey in the UI is defined in this file.
  gray: colorsTuple([
    '#f8f9fa',
    '#f1f3f5',
    '#e9ecef',
    '#dee2e6',
    '#ced4da',
    '#adb5bd',
    '#868e96',
    '#495057',
    '#343a40',
    '#212529',
  ]),
};

const fontSizes = {
  xs: '0.75rem',
  sm: '0.875rem',
  md: '1rem',
  lg: '1.125rem',
  xl: '1.25rem',
  micro: '0.6875rem', // 11px: eyebrow labels and the logo caption
  figure: '1.375rem', // 22px: sub-headline numbers in the county panel and timeline
  title: '1.625rem', // 26px: page titles on phones
  stat: '2rem', // 32px: page titles from sm up and big stat values
  display: '2.5rem', // 40px: hero numbers and the h1 size
};

export const tokens = {
  palette,

  // Series and map colours. Brand values reuse the palette; the rest are chart-only colours.
  chart: {
    productCost: palette.navy[6],
    excise: palette.brand[6],
    vat: '#2499d6',
    spread: '#7cc6ff',
    retail: palette.black,
    euro95: '#2499d6',
    euro98: '#eb6834',
    diesel: '#4a3aa7',
  },

  map: {
    growthLight: palette.positive[0],
    growthStrong: palette.positive[6],
    declineLight: palette.danger[0],
    declineStrong: palette.danger[6],
    none: palette.navy[0],
    border: palette.navy[3],
    selectedBorder: palette.brand[6],
    borderHover: palette.navy[6],
    selectedFill: '#5ff0a8',
    selectedStroke: '#00b8ff',
    selectedGlow: 'rgba(64, 213, 255, 0.85)',
    fillOpacity: 0.85,
    selectedFillOpacity: 1,
    strokeWidth: 0.8,
    selectedStrokeWidth: 1.8,
    selectedOutlineWidth: 3,
    glowRadius: 6,
    hoverBrightness: 1.07,
    selectedBrightness: 1.12,
    transition: 'fill 300ms, fill-opacity 180ms, stroke 180ms, filter 150ms',
  },

  hero: {
    gradient: 'linear-gradient(115deg, #d9f5ff 0%, #eefaff 45%, #ffffff 100%)',
  },

  header: {
    background: palette.white,
  },

  motion: {
    revealMs: 420,
    revealFastMs: 300,
    revealEasing: 'cubic-bezier(0.22, 0.61, 0.36, 1)',
    revealDistance: '10px',
    // Share of a block that must be on screen before it fades in (RevealOnScroll).
    revealThreshold: 0.15,
    countUpMs: 700,
    countUpFastMs: 500,
    countUpSlowMs: 900,
    tabFadeMs: 200,
  },

  // Letter-spacing for uppercase labels.
  tracking: {
    eyebrow: '0.16em',
    label: '0.12em',
    wide: '0.2em',
    caps: '0.08em',
    captions: '0.06em',
  },

  // Recharts options, shared by the charts so they look alike.
  plot: {
    lineWidth: 2,
    lineWidthBold: 2.5,
    dotRadius: 3,
    dotRadiusSmall: 2.5,
    dotStroke: 1.5,
    dotStrokeSmall: 1,
    activeDotRadius: 5,
    activeDotRadiusSmall: 4,
    activeDotStroke: 2,
    areaFillOpacity: 0.9,
    axisWidth: 48,
    axisWidthCompact: 56,
    axisWidthWide: 64,
    tickGap: 40,
    tickGapWide: 48,
    tickGapCompact: 80,
    tickEdgePad: 16,
  },

  // Fixed sizes in px (or rem where noted). Layout values that Mantine props cannot express by name.
  size: {
    headerHeight: 72,
    logo: 14.4, // 18 px × 0.8: header logo 20% smaller
    drawer: 300,
    menu: 300,
    touchTarget: 44,
    selectProduct: 160,
    selectPeriod: 140,
    legendBar: 120,
    dot: 10,
    dotSmall: 8,
    hairline: 1, // card and panel borders
    underline: 2, // active navigation underline
    accentBar: 6, // left colour bar on the county panel
    timelineBullet: 20,
    timelineLine: 2,
    carousel: 144,
    measureWide: 680, // max width of the hero title
    measure: 620, // max width of the hero text
    chartSmall: 220,
    chart: 300,
    chartLarge: 320,
    panel: 460,
    notFound: 360,
    routeFallback: 240,
    loading: {
      default: 120,
      page: 520,
      latest: 118,
      components: 150,
      status: 170,
      forecast: 260,
      feed: 320,
      demandForecast: 200,
    },
  },
};

export const theme = createTheme({
  primaryColor: 'navy',
  primaryShade: 6,
  // Cyan-filled buttons get the dark brand text automatically, like the primary buttons on alexela.ee.
  autoContrast: true,
  white: palette.white,
  black: palette.black,
  // Mantine defaults to `cursor: default` on interactive elements; links and buttons should
  // look clickable everywhere on the site.
  cursorType: 'pointer',
  fontFamily: 'Commissioner, ui-sans-serif, system-ui, sans-serif',
  defaultRadius: 'lg',
  // Spacing scale: the Mantine defaults (xs-xl) plus the three steps the layout needs.
  spacing: {
    xxs: '0.25rem', // 4px
    xs: '0.625rem', // 10px
    sm: '0.75rem', // 12px
    md: '1rem', // 16px
    lg: '1.25rem', // 20px
    xl: '2rem', // 32px
    xxl: '2.5rem', // 40px
    xxxl: '3rem', // 48px
  },
  fontSizes,
  lineHeights: {
    xs: '1.4',
    sm: '1.45',
    md: '1.55',
    lg: '1.6',
    xl: '1.65',
    tight: '1.1',
    snug: '1.2',
    heading: '1.25',
  },
  shadows: {
    // Same soft shadow as the alexela.ee header.
    header: '0 2px 4px 0 rgba(0, 55, 153, .05), 1px 2px 8px 0 rgba(52, 64, 84, .08)',
  },
  headings: {
    fontWeight: '800',
    textWrap: 'balance',
    sizes: {
      h1: { fontSize: fontSizes.display, lineHeight: '1.2' },
      h2: { fontSize: '1.5rem', lineHeight: '1.25' },
    },
  },
  colors: {
    gray: palette.gray,
    navy: palette.navy,
    brand: palette.brand,
    positive: palette.positive,
    danger: palette.danger,
  },
  components: {
    Button: { defaultProps: { radius: 'xl' } },
    Card: { defaultProps: { withBorder: true } },
  },
});

// Exposes the tokens that SCSS needs as CSS variables. MantineProvider in main.tsx applies this.
export const cssVariablesResolver: CSSVariablesResolver = () => ({
  variables: {
    '--fpc-reveal-duration': `${tokens.motion.revealMs}ms`,
    '--fpc-reveal-easing': tokens.motion.revealEasing,
    '--fpc-reveal-distance': tokens.motion.revealDistance,
    '--fpc-carousel-dot': `${tokens.size.dotSmall}px`,
    '--fpc-map-selected-fill': tokens.map.selectedFill,
    '--fpc-map-selected-stroke': tokens.map.selectedStroke,
    '--fpc-map-selected-glow': tokens.map.selectedGlow,
    '--fpc-map-selected-outline': `${tokens.map.selectedOutlineWidth}px`,
    '--fpc-map-glow-radius': `${tokens.map.glowRadius}px`,
    '--fpc-map-selected-brightness': String(tokens.map.selectedBrightness),
    '--fpc-map-hover-brightness': String(tokens.map.hoverBrightness),
    '--fpc-map-transition': tokens.map.transition,
    '--fpc-body-background': palette.white,
  },
  light: {},
  dark: {},
});
